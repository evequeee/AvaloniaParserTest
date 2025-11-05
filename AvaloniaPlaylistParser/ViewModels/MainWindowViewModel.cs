using System;
using System.Collections.ObjectModel;
using System.Reactive;
using System.Threading.Tasks;
using ReactiveUI;
using AvaloniaPlaylistParser.Models;
using AvaloniaPlaylistParser.Services;

namespace AvaloniaPlaylistParser.ViewModels
{
    public class MainWindowViewModel : ViewModelBase, IDisposable
    {
        private readonly SeleniumPlaylistParserService _parserService;
        private string _playlistUrl = string.Empty;
        private PlaylistInfo? _currentPlaylist;
        private bool _isLoading;
        private string _debugInfo = string.Empty;

        public MainWindowViewModel()
        {
            _parserService = new SeleniumPlaylistParserService();
            Songs = new ObservableCollection<SongInfo>();
            ParseCommand = ReactiveCommand.CreateFromTask(ParsePlaylistAsync);
        }

        public string PlaylistUrl
        {
            get => _playlistUrl;
            set => this.RaiseAndSetIfChanged(ref _playlistUrl, value);
        }

        public PlaylistInfo? CurrentPlaylist
        {
            get => _currentPlaylist;
            set => this.RaiseAndSetIfChanged(ref _currentPlaylist, value);
        }

        public bool IsLoading
        {
            get => _isLoading;
            set => this.RaiseAndSetIfChanged(ref _isLoading, value);
        }

        public string DebugInfo
        {
            get => _debugInfo;
            set => this.RaiseAndSetIfChanged(ref _debugInfo, value);
        }

        public ObservableCollection<SongInfo> Songs { get; }

        public ReactiveCommand<Unit, Unit> ParseCommand { get; }

        private async Task ParsePlaylistAsync()
        {
            if (string.IsNullOrWhiteSpace(PlaylistUrl))
                return;

            IsLoading = true;
            Songs.Clear();
            CurrentPlaylist = null;
            DebugInfo = "Starting parse...";

            try
            {
                var (playlist, songs, debugInfo) = await _parserService.ParsePlaylistAsync(PlaylistUrl);
                
                DebugInfo = debugInfo;
                CurrentPlaylist = playlist;
                
                foreach (var song in songs)
                {
                    Songs.Add(song);
                }
            }
            catch (Exception ex)
            {
                DebugInfo = $"Error: {ex.Message}\n{ex.StackTrace}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        public void Dispose()
        {
            _parserService?.Dispose();
        }
    }
}
