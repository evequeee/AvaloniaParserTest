using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;
using AvaloniaPlaylistParser.Models;

namespace AvaloniaPlaylistParser.Services
{
    public class SeleniumPlaylistParserService : IDisposable
    {
        private IWebDriver? _driver;

        public async Task<(PlaylistInfo? Playlist, List<SongInfo> Songs, string DebugInfo)> ParsePlaylistAsync(string url)
        {
            var debugInfo = new StringBuilder();
            var songs = new List<SongInfo>();
            PlaylistInfo? playlist = null;

            try
            {
                debugInfo.AppendLine($"Initializing Chrome driver...");
                
                var options = new ChromeOptions();
                
                // Make the browser look more like a real user
                options.AddArgument("--disable-blink-features=AutomationControlled");
                options.AddArgument("--disable-dev-shm-usage");
                options.AddArgument("--no-sandbox");
                options.AddArgument("--window-size=1920,1080");
                options.AddArgument("user-agent=Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                
                // Disable automation flags - using AddExcludedArgument
                options.AddExcludedArgument("enable-automation");
                options.AddAdditionalOption("useAutomationExtension", false);
                
                _driver = new ChromeDriver(options);
                
                // Hide webdriver property
                ((IJavaScriptExecutor)_driver).ExecuteScript("Object.defineProperty(navigator, 'webdriver', {get: () => undefined})");
                
                debugInfo.AppendLine($"Navigating to: {url}");
                _driver.Navigate().GoToUrl(url);
                
                // Wait for the page to load
                debugInfo.AppendLine("Waiting for page to load...");
                await Task.Delay(10000); // Wait even longer for JavaScript to execute
                
                // Try scrolling to load more content
                ((IJavaScriptExecutor)_driver).ExecuteScript("window.scrollTo(0, document.body.scrollHeight);");
                await Task.Delay(2000);
                
                // Save screenshot for debugging
                try
                {
                    var screenshot = ((ITakesScreenshot)_driver).GetScreenshot();
                    var screenshotPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "amazon_music_screenshot.png");
                    screenshot.SaveAsFile(screenshotPath);
                    debugInfo.AppendLine($"Screenshot saved to: {screenshotPath}");
                }
                catch { }
                
                // Save HTML for debugging
                try
                {
                    var pageSource = _driver.PageSource;
                    var htmlPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "amazon_music_selenium.html");
                    await File.WriteAllTextAsync(htmlPath, pageSource);
                    debugInfo.AppendLine($"HTML saved to: {htmlPath}");
                    debugInfo.AppendLine($"Page source length: {pageSource.Length}");
                }
                catch { }
                
                // Check if we got an error page
                var pageTitle = _driver.Title;
                debugInfo.AppendLine($"Page title: {pageTitle}");
                
                if (pageTitle.Contains("Sorry") || pageTitle.Contains("Error") || _driver.PageSource.Contains("something went wrong"))
                {
                    debugInfo.AppendLine("Amazon Music is blocking automated access!");
                    debugInfo.AppendLine("Possible solutions:");
                    debugInfo.AppendLine("1. You need to be logged into Amazon Music");
                    debugInfo.AppendLine("2. Amazon Music may require authentication");
                    debugInfo.AppendLine("3. Consider using a logged-in Chrome profile");
                    debugInfo.AppendLine("4. The URL might require a subscription");
                    
                    return (null, songs, debugInfo.ToString());
                }
                
                // Extract playlist info
                playlist = ExtractPlaylistInfo(_driver, debugInfo);
                
                // Extract songs
                songs = ExtractSongs(_driver, debugInfo);
                
                debugInfo.AppendLine($"Found {songs.Count} songs");
            }
            catch (Exception ex)
            {
                debugInfo.AppendLine($"ERROR: {ex.Message}");
                debugInfo.AppendLine($"Stack Trace: {ex.StackTrace}");
            }

            return (playlist, songs, debugInfo.ToString());
        }

        private PlaylistInfo ExtractPlaylistInfo(IWebDriver driver, StringBuilder debugInfo)
        {
            var playlist = new PlaylistInfo();

            try
            {
                // Debug: List all h1 elements
                var allH1s = driver.FindElements(By.TagName("h1"));
                debugInfo.AppendLine($"Found {allH1s.Count} h1 elements");
                foreach (var h1 in allH1s.Take(5))
                {
                    debugInfo.AppendLine($"  h1: '{h1.Text}'");
                }
                
                // Try to find title - expanded selectors
                var titleSelectors = new[]
                {
                    By.CssSelector("music-detail-header h1"),
                    By.CssSelector("div.headline"),
                    By.CssSelector("h1.headline"),
                    By.CssSelector("[class*='headline']"),
                    By.CssSelector("h1[class*='headline']"),
                    By.CssSelector("music-headline h1"),
                    By.CssSelector("music-headline"),
                    By.TagName("h1"),
                    By.XPath("//h1[not(contains(text(), 'Sorry'))]"),
                };

                foreach (var selector in titleSelectors)
                {
                    try
                    {
                        var elements = driver.FindElements(selector);
                        foreach (var element in elements)
                        {
                            var text = element.Text?.Trim() ?? "";
                            if (!string.IsNullOrWhiteSpace(text) && !text.Contains("Sorry") && !text.Contains("went wrong"))
                            {
                                playlist.Name = text;
                                debugInfo.AppendLine($"Found title using {selector}: {playlist.Name}");
                                break;
                            }
                        }
                        if (!string.IsNullOrWhiteSpace(playlist.Name))
                            break;
                    }
                    catch { }
                }

                // Try to find image
                var imageSelectors = new[]
                {
                    By.CssSelector("music-image img"),
                    By.CssSelector("music-detail-header img"),
                    By.CssSelector("img[class*='image']"),
                    By.CssSelector("[class*='image-wrapper'] img"),
                    By.XPath("//img[contains(@src, 'amazon')]"),
                };

                foreach (var selector in imageSelectors)
                {
                    try
                    {
                        var element = driver.FindElement(selector);
                        var src = element.GetAttribute("src");
                        if (!string.IsNullOrWhiteSpace(src) && !src.Contains("data:image"))
                        {
                            playlist.AvatarUrl = src;
                            debugInfo.AppendLine($"Found image: {src.Substring(0, Math.Min(100, src.Length))}...");
                            break;
                        }
                    }
                    catch { }
                }

                // Try to find description
                var descSelectors = new[]
                {
                    By.CssSelector("music-detail-header [class*='description']"),
                    By.CssSelector("[class*='description']"),
                    By.CssSelector("music-text-stencil"),
                    By.CssSelector("[class*='subtitle']"),
                };

                foreach (var selector in descSelectors)
                {
                    try
                    {
                        var element = driver.FindElement(selector);
                        var text = element.Text?.Trim() ?? "";
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            playlist.Description = text;
                            debugInfo.AppendLine($"Found description: {text.Substring(0, Math.Min(50, text.Length))}...");
                            break;
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                debugInfo.AppendLine($"Error extracting playlist info: {ex.Message}");
            }

            return playlist;
        }

        private List<SongInfo> ExtractSongs(IWebDriver driver, StringBuilder debugInfo)
        {
            var songs = new List<SongInfo>();

            try
            {
                // Look for the track table/list container
                var containerSelectors = new[]
                {
                    By.CssSelector("music-table-row"),
                    By.CssSelector("music-image-row"),
                    By.TagName("music-table-row"),
                    By.TagName("music-image-row"),
                };

                IReadOnlyCollection<IWebElement>? trackElements = null;

                foreach (var selector in containerSelectors)
                {
                    try
                    {
                        trackElements = driver.FindElements(selector);
                        if (trackElements.Count > 0)
                        {
                            debugInfo.AppendLine($"Found {trackElements.Count} potential track rows using: {selector}");
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        debugInfo.AppendLine($"Error with selector {selector}: {ex.Message}");
                    }
                }

                if (trackElements == null || trackElements.Count == 0)
                {
                    debugInfo.AppendLine("No track container found. Trying alternative approach...");
                    
                    // Try to find music-link elements that are likely song titles
                    var musicLinks = driver.FindElements(By.TagName("music-link"));
                    debugInfo.AppendLine($"Found {musicLinks.Count} music-link elements");
                    
                    // Group music-links by their parent to identify song rows
                    var linksByParent = musicLinks
                        .Where(link => !string.IsNullOrWhiteSpace(link.Text))
                        .GroupBy(link => link.FindElement(By.XPath("./..")))
                        .Where(g => g.Count() >= 1)
                        .ToList();
                    
                    debugInfo.AppendLine($"Found {linksByParent.Count} potential song containers");
                    
                    foreach (var group in linksByParent.Take(100)) // Limit to 100 songs
                    {
                        try
                        {
                            var song = new SongInfo();
                            var links = group.ToList();
                            
                            // First link is usually the song name
                            if (links.Count > 0)
                            {
                                song.SongName = links[0].Text?.Trim() ?? "";
                            }
                            
                            // Second link is usually the artist
                            if (links.Count > 1)
                            {
                                song.ArtistName = links[1].Text?.Trim() ?? "";
                            }
                            
                            // Third link might be the album
                            if (links.Count > 2)
                            {
                                song.AlbumName = links[2].Text?.Trim() ?? "";
                            }
                            
                            // Try to find duration in the parent element
                            try
                            {
                                var parent = group.Key;
                                var text = parent.Text ?? "";
                                var match = System.Text.RegularExpressions.Regex.Match(text, @"\d+:\d+");
                                if (match.Success)
                                {
                                    song.Duration = match.Value;
                                }
                            }
                            catch { }
                            
                            if (!string.IsNullOrWhiteSpace(song.SongName))
                            {
                                songs.Add(song);
                                debugInfo.AppendLine($"Added: {song.SongName} - {song.ArtistName}");
                            }
                        }
                        catch (Exception ex)
                        {
                            debugInfo.AppendLine($"Error parsing link group: {ex.Message}");
                        }
                    }
                    
                    return songs;
                }

                debugInfo.AppendLine($"Processing {trackElements.Count} track elements...");

                foreach (var track in trackElements)
                {
                    try
                    {
                        var song = new SongInfo();
                        
                        // Get all music-link elements within this track
                        var links = track.FindElements(By.TagName("music-link")).ToList();
                        
                        if (links.Count > 0)
                        {
                            song.SongName = links[0].Text?.Trim() ?? "";
                        }
                        
                        if (links.Count > 1)
                        {
                            song.ArtistName = links[1].Text?.Trim() ?? "";
                        }
                        
                        if (links.Count > 2)
                        {
                            song.AlbumName = links[2].Text?.Trim() ?? "";
                        }
                        
                        // Try to find duration
                        var trackText = track.Text ?? "";
                        var durationMatch = System.Text.RegularExpressions.Regex.Match(trackText, @"\d+:\d+");
                        if (durationMatch.Success)
                        {
                            song.Duration = durationMatch.Value;
                        }

                        if (!string.IsNullOrWhiteSpace(song.SongName))
                        {
                            songs.Add(song);
                            debugInfo.AppendLine($"Added: {song.SongName} - {song.ArtistName} - {song.AlbumName} ({song.Duration})");
                        }
                    }
                    catch (Exception ex)
                    {
                        debugInfo.AppendLine($"Error parsing track: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                debugInfo.AppendLine($"Error extracting songs: {ex.Message}");
                debugInfo.AppendLine($"Stack: {ex.StackTrace}");
            }

            return songs;
        }

        public void Dispose()
        {
            _driver?.Quit();
            _driver?.Dispose();
        }
    }
}