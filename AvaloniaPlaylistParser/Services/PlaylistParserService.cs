using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using HtmlAgilityPack;
using AvaloniaPlaylistParser.Models;

namespace AvaloniaPlaylistParser.Services
{
    public class PlaylistParserService
    {
        private readonly HttpClient _httpClient;

        public PlaylistParserService()
        {
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            _httpClient.DefaultRequestHeaders.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/webp,*/*;q=0.8");
            _httpClient.DefaultRequestHeaders.Add("Accept-Language", "en-US,en;q=0.9");
        }

        public async Task<(PlaylistInfo? Playlist, List<SongInfo> Songs, string DebugInfo)> ParsePlaylistAsync(string url)
        {
            var debugInfo = new StringBuilder();
            
            try
            {
                debugInfo.AppendLine($"Fetching URL: {url}");
                var html = await _httpClient.GetStringAsync(url);
                
                debugInfo.AppendLine($"HTML Length: {html.Length} characters");
                
                // Save HTML to file for debugging
                var debugPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "amazon_music_debug.html");
                await File.WriteAllTextAsync(debugPath, html);
                debugInfo.AppendLine($"HTML saved to: {debugPath}");
                
                var doc = new HtmlDocument();
                doc.LoadHtml(html);

                var playlist = ExtractPlaylistInfo(doc, debugInfo);
                var songs = ExtractSongs(doc, debugInfo);

                debugInfo.AppendLine($"Found {songs.Count} songs");
                
                return (playlist, songs, debugInfo.ToString());
            }
            catch (Exception ex)
            {
                debugInfo.AppendLine($"ERROR: {ex.Message}");
                debugInfo.AppendLine($"Stack Trace: {ex.StackTrace}");
                return (null, new List<SongInfo>(), debugInfo.ToString());
            }
        }

        private PlaylistInfo ExtractPlaylistInfo(HtmlDocument doc, StringBuilder debugInfo)
        {
            var playlist = new PlaylistInfo();

            // Debug: Check what h1 tags exist
            var allH1 = doc.DocumentNode.SelectNodes("//h1");
            debugInfo.AppendLine($"Found {allH1?.Count ?? 0} h1 tags");
            
            // Try to extract playlist/album name with more specific selectors
            var nameNode = doc.DocumentNode.SelectSingleNode("//h1[@data-testid='playlist-title']")
                ?? doc.DocumentNode.SelectSingleNode("//h1[@data-testid='album-title']")
                ?? doc.DocumentNode.SelectSingleNode("//div[contains(@class, 'music-headline')]//h1")
                ?? doc.DocumentNode.SelectSingleNode("//h1[@class='headline']") 
                ?? doc.DocumentNode.SelectSingleNode("//h1");
            
            if (nameNode != null)
            {
                playlist.Name = nameNode.InnerText.Trim();
                debugInfo.AppendLine($"Playlist name found: {playlist.Name}");
            }
            else
            {
                debugInfo.AppendLine("Playlist name NOT found");
            }

            // Try to extract avatar/cover image
            var imageNode = doc.DocumentNode.SelectSingleNode("//img[@data-testid='playlist-image']")
                ?? doc.DocumentNode.SelectSingleNode("//img[@data-testid='album-image']")
                ?? doc.DocumentNode.SelectSingleNode("//div[@data-testid='music-image']//img")
                ?? doc.DocumentNode.SelectSingleNode("//img[contains(@class, 'playlist-image')]")
                ?? doc.DocumentNode.SelectSingleNode("//img[contains(@class, 'album-art')]");
            
            if (imageNode != null)
            {
                playlist.AvatarUrl = imageNode.GetAttributeValue("src", string.Empty);
                debugInfo.AppendLine($"Image found: {playlist.AvatarUrl}");
            }
            else
            {
                debugInfo.AppendLine("Image NOT found");
            }

            // Try to extract description
            var descNode = doc.DocumentNode.SelectSingleNode("//div[@data-testid='playlist-description']")
                ?? doc.DocumentNode.SelectSingleNode("//div[@data-testid='album-description']")
                ?? doc.DocumentNode.SelectSingleNode("//div[contains(@class, 'playlist-description')]")
                ?? doc.DocumentNode.SelectSingleNode("//div[contains(@class, 'description')]");
            
            if (descNode != null)
            {
                playlist.Description = descNode.InnerText.Trim();
                debugInfo.AppendLine($"Description found: {playlist.Description.Substring(0, Math.Min(50, playlist.Description.Length))}...");
            }
            else
            {
                debugInfo.AppendLine("Description NOT found");
            }

            return playlist;
        }

        private List<SongInfo> ExtractSongs(HtmlDocument doc, StringBuilder debugInfo)
        {
            var songs = new List<SongInfo>();

            // Try different possible selectors for song rows
            var songNodes = doc.DocumentNode.SelectNodes("//div[@data-testid='music-track']")
                ?? doc.DocumentNode.SelectNodes("//tr[@data-testid='music-track']")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'music-track')]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'track-row')]")
                ?? doc.DocumentNode.SelectNodes("//tr[contains(@class, 'track')]")
                ?? doc.DocumentNode.SelectNodes("//li[contains(@class, 'song')]");

            debugInfo.AppendLine($"Song nodes found: {songNodes?.Count ?? 0}");

            if (songNodes == null)
            {
                // Try to see what elements are available
                var allDivs = doc.DocumentNode.SelectNodes("//div[@class]");
                debugInfo.AppendLine($"Total divs with classes: {allDivs?.Count ?? 0}");
                
                if (allDivs != null && allDivs.Count > 0)
                {
                    debugInfo.AppendLine("Sample div classes:");
                    for (int i = 0; i < Math.Min(10, allDivs.Count); i++)
                    {
                        debugInfo.AppendLine($"  - {allDivs[i].GetAttributeValue("class", "no-class")}");
                    }
                }
                
                return songs;
            }

            foreach (var node in songNodes)
            {
                var song = new SongInfo();

                // Extract song name
                var songNameNode = node.SelectSingleNode(".//div[@data-testid='track-title']")
                    ?? node.SelectSingleNode(".//span[@data-testid='track-title']")
                    ?? node.SelectSingleNode(".//div[contains(@class, 'song-name')]")
                    ?? node.SelectSingleNode(".//span[contains(@class, 'title')]")
                    ?? node.SelectSingleNode(".//div[contains(@class, 'title')]");
                
                if (songNameNode != null)
                    song.SongName = songNameNode.InnerText.Trim();

                // Extract artist name
                var artistNode = node.SelectSingleNode(".//div[@data-testid='track-artist']")
                    ?? node.SelectSingleNode(".//span[@data-testid='track-artist']")
                    ?? node.SelectSingleNode(".//div[contains(@class, 'artist')]")
                    ?? node.SelectSingleNode(".//span[contains(@class, 'artist')]")
                    ?? node.SelectSingleNode(".//a[contains(@class, 'artist')]");
                
                if (artistNode != null)
                    song.ArtistName = artistNode.InnerText.Trim();

                // Extract album name
                var albumNode = node.SelectSingleNode(".//div[@data-testid='track-album']")
                    ?? node.SelectSingleNode(".//span[@data-testid='track-album']")
                    ?? node.SelectSingleNode(".//div[contains(@class, 'album')]")
                    ?? node.SelectSingleNode(".//span[contains(@class, 'album')]")
                    ?? node.SelectSingleNode(".//a[contains(@class, 'album')]");
                
                if (albumNode != null)
                    song.AlbumName = albumNode.InnerText.Trim();

                // Extract duration
                var durationNode = node.SelectSingleNode(".//div[@data-testid='track-duration']")
                    ?? node.SelectSingleNode(".//span[@data-testid='track-duration']")
                    ?? node.SelectSingleNode(".//div[contains(@class, 'duration')]")
                    ?? node.SelectSingleNode(".//span[contains(@class, 'duration')]")
                    ?? node.SelectSingleNode(".//span[contains(@class, 'time')]");
                
                if (durationNode != null)
                    song.Duration = durationNode.InnerText.Trim();

                if (!string.IsNullOrEmpty(song.SongName))
                {
                    songs.Add(song);
                    debugInfo.AppendLine($"Added song: {song.SongName}");
                }
            }

            return songs;
        }
    }
}