using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameHub.Core.Domain;
using GameHub.Core.Services;
using System.Collections.ObjectModel;

namespace GameHub.App.ViewModels;

public partial class LibraryViewModel(LibraryService libraryService) : ObservableObject
{
    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private bool isLoading;

    public ObservableCollection<Game> Games { get; } = [];

    [RelayCommand]
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (IsLoading) return;
        try
        {
            IsLoading = true;
            var results = await libraryService.GetGamesAsync(new LibraryQuery(Search: SearchText), cancellationToken);
            Games.Clear();
            foreach (var game in results) Games.Add(game);
        }
        finally
        {
            IsLoading = false;
        }
    }
}
