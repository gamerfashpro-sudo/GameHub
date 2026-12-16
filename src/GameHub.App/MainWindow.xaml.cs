using GameHub.Core.Contracts;
using GameHub.Core.Domain;
using GameHub.Core.Services;
using GameHub.Infrastructure.Tracking;
using GameHub.Infrastructure.Persistence;
using GameHub.Infrastructure.Export;
using GameHub.Infrastructure.Diagnostics;
using GameHub.Infrastructure.Launching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Text;
using Windows.Storage.Pickers;
using System.Globalization;
using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;

namespace GameHub.App;

public sealed partial class MainWindow : Window
{
    private readonly LibraryService _libraryService;
    private readonly GameCollectionService _collectionService;
    private readonly NewsService _newsService;
    private readonly RecommendationService _recommendationService;
    private readonly DatabaseBackupService _backupService;
    private readonly LibraryCsvExportService _csvExportService;
    private readonly DiagnosticsExportService _diagnosticsExportService;
    private readonly UserPreferencesService _preferencesService;
    private readonly IGameRepository _repository;
    private readonly IPlaySessionRepository _sessionRepository;
    private readonly IGameLauncher _gameLauncher;
    private readonly PlaySessionService _playSessionService;
    private readonly IEnumerable<IPlatformIntegration> _integrations;
    private LibraryQuery _query = new();
    private bool _isReady;
    private bool _isUpdatingGenreFilter;
    private readonly DispatcherTimer _searchDebounceTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private string _detailsReturnPageTitle = "Library";
    private string _detailsReturnPageSubtitle = "Все ваши игры в одном месте.";

    public MainWindow()
    {
        InitializeComponent();
        TrySetWindowIcon();
        Content.KeyDown += MainWindow_KeyDown;
        _searchDebounceTimer.Tick += SearchDebounceTimer_Tick;
        Activated += MainWindow_Activated;
        _libraryService = App.Services.GetRequiredService<LibraryService>();
        _collectionService = App.Services.GetRequiredService<GameCollectionService>();
        _newsService = App.Services.GetRequiredService<NewsService>();
        _recommendationService = App.Services.GetRequiredService<RecommendationService>();
        _backupService = App.Services.GetRequiredService<DatabaseBackupService>();
        _csvExportService = App.Services.GetRequiredService<LibraryCsvExportService>();
        _diagnosticsExportService = App.Services.GetRequiredService<DiagnosticsExportService>();
        _preferencesService = App.Services.GetRequiredService<UserPreferencesService>();
        _repository = App.Services.GetRequiredService<IGameRepository>();
        _sessionRepository = App.Services.GetRequiredService<IPlaySessionRepository>();
        _gameLauncher = App.Services.GetRequiredService<IGameLauncher>();
        _playSessionService = App.Services.GetRequiredService<PlaySessionService>();
        _integrations = App.Services.GetServices<IPlatformIntegration>();
        _ = InitializeWindowAsync();
    }


    private void TrySetWindowIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "GameHub.ico");
            if (!File.Exists(iconPath)) return;
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId).SetIcon(iconPath);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Не удалось установить значок окна GameHub: {ex.Message}"); }
    }

    private void MainWindow_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.F11) return;
        ToggleFullScreen();
        e.Handled = true;
    }

    private void ToggleFullScreen_Click(object sender, RoutedEventArgs e) => ToggleFullScreen();

    private void ToggleFullScreen()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        appWindow.SetPresenter(appWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen
            ? AppWindowPresenterKind.Overlapped
            : AppWindowPresenterKind.FullScreen);
    }

    private async void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (!_isReady || args.WindowActivationState == WindowActivationState.Deactivated) return;
        if (PageTitle.Text == "Библиотека") await RefreshLibraryAsync();
        else if (PageTitle.Text == "Статистика") await RefreshStatisticsAsync();
    }

    private async Task InitializeWindowAsync()
    {
        try
        {
            var preferences = await _preferencesService.LoadAsync();
            _query = new LibraryQuery(
                Search: preferences.Search,
                Installed: preferences.FavoritesOnly ? null : preferences.InstalledOnly ? true : null,
                FavoritesOnly: preferences.FavoritesOnly,
                PlatformId: preferences.PlatformId,
                Genre: preferences.Genre,
                Sort: Enum.TryParse<GameSort>(preferences.Sort, out var sort) && Enum.IsDefined(typeof(GameSort), sort)
                    ? sort
                    : GameSort.Title);

            SearchBox.Text = preferences.Search;
            SortSelector.SelectedItem = SortSelector.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), preferences.Sort, StringComparison.OrdinalIgnoreCase))
                ?? SortSelector.Items.OfType<ComboBoxItem>().FirstOrDefault();
            ViewSelector.SelectedItem = ViewSelector.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), preferences.View, StringComparison.OrdinalIgnoreCase))
                ?? ViewSelector.Items.OfType<ComboBoxItem>().FirstOrDefault();
            PlatformFilter.SelectedItem = PlatformFilter.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), preferences.PlatformId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                ?? PlatformFilter.Items.OfType<ComboBoxItem>().FirstOrDefault();
            ThemeSelector.SelectedItem = ThemeSelector.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), preferences.Theme, StringComparison.OrdinalIgnoreCase))
                ?? ThemeSelector.Items.OfType<ComboBoxItem>().FirstOrDefault();
            ApplyTheme(preferences.Theme);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Не удалось загрузить настройки GameHub: {ex.Message}");
        }

        try { await RefreshGenreFilterAsync(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Не удалось подготовить фильтры жанров: {ex.Message}"); }
        _isReady = true;
        await RefreshLibraryAsync();
    }

    private async Task SavePreferencesAsync()
    {
        if (!_isReady) return;
        try
        {
            var view = (ViewSelector.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Grid";
            var sort = (SortSelector.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Title";
            var platform = (PlatformFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            await _preferencesService.SaveAsync(new UserPreferences(
                View: view,
                Sort: sort,
                PlatformId: platform,
                Genre: _query.Genre,
                Search: SearchBox.Text,
                InstalledOnly: _query.Installed == true,
                FavoritesOnly: _query.FavoritesOnly,
                Theme: (ThemeSelector.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "System"));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Не удалось сохранить настройки GameHub: {ex.Message}");
        }
    }

    private async Task RefreshLibraryAsync()
    {
        try
        {
            var games = await _libraryService.GetGamesAsync(_query);
            await RefreshGenreFilterAsync();
            var coverTask = EnsureSteamCoversAsync(games);
            var rows = games.Select(game => new GamePresentation(game)).ToArray();
            GamesGrid.ItemsSource = rows;
            GamesList.ItemsSource = rows;
            GamesCompact.ItemsSource = rows;
            _ = coverTask.ContinueWith(_ => DispatcherQueue.TryEnqueue(() =>
            {
                var refreshedRows = games.Select(game => new GamePresentation(game)).ToArray();
                GamesGrid.ItemsSource = refreshedRows;
                GamesList.ItemsSource = refreshedRows;
                GamesCompact.ItemsSource = refreshedRows;
            }), TaskScheduler.Default);
            LibraryCount.Text = $"{games.Count} {GetGameWord(games.Count)}";
            EmptyState.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            GamesGrid.Visibility = games.Count == 0 || ViewSelector.SelectedIndex != 0 ? Visibility.Collapsed : Visibility.Visible;
            GamesList.Visibility = games.Count == 0 || ViewSelector.SelectedIndex != 1 ? Visibility.Collapsed : Visibility.Visible;
            GamesCompact.Visibility = games.Count == 0 || ViewSelector.SelectedIndex != 2 ? Visibility.Collapsed : Visibility.Visible;

            var total = games.Sum(g => g.TotalPlaytimeSeconds);
            var installed = games.Count(g => g.IsInstalled);
            var favorites = games.Count(g => g.IsFavorite);
            LibrarySummary.Text = $"Установлено: {installed}  ·  В избранном: {favorites}  ·  Учтено: {FormatDuration(total)}";
            EmptyTitle.Text = string.IsNullOrWhiteSpace(_query.Search) && !_query.FavoritesOnly && _query.Installed is null
                ? "Библиотека пока пуста" : "Игры не найдены";
            EmptyDescription.Text = EmptyTitle.Text == "Библиотека пока пуста"
                ? "Добавьте игру вручную или выполните поиск в поддерживаемых лаунчерах."
                : "Измените запрос или сбросьте один из фильтров.";
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось загрузить библиотеку", ex.Message);
        }
    }


    private static readonly HttpClient CoverHttpClient = new() { Timeout = TimeSpan.FromSeconds(8) };

    private async Task EnsureSteamCoversAsync(IReadOnlyList<Game> games)
    {
        var coverDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameHub", "covers");
        try { Directory.CreateDirectory(coverDirectory); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Не удалось создать кэш обложек: {ex.Message}"); return; }

        var missing = games.Where(game => game.PlatformId.Equals("steam", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(game.PlatformGameId)
            && uint.TryParse(game.PlatformGameId, out _)
            && (string.IsNullOrWhiteSpace(game.CoverPath) || !File.Exists(game.CoverPath)))
            .Take(24).ToArray();

        await Task.WhenAll(missing.Select(async game =>
        {
            var destination = Path.Combine(coverDirectory, $"{game.PlatformGameId}.jpg");
            try
            {
                if (!File.Exists(destination))
                {
                    var urls = new[]
                    {
                        $"https://cdn.akamai.steamstatic.com/steam/apps/{game.PlatformGameId}/library_600x900.jpg",
                        $"https://cdn.akamai.steamstatic.com/steam/apps/{game.PlatformGameId}/header.jpg"
                    };
                    var saved = false;
                    foreach (var url in urls)
                    {
                        using var response = await CoverHttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
                            continue;
                        if (response.Content.Headers.ContentLength is > 20_000_000) continue;
                        var bytes = await response.Content.ReadAsByteArrayAsync();
                        if (bytes.Length == 0 || bytes.Length > 20_000_000) continue;
                        await File.WriteAllBytesAsync(destination, bytes);
                        saved = true;
                        break;
                    }
                    if (!saved) return;
                }
                game.SetCover(destination);
                await _repository.UpdateAsync(game);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Не удалось загрузить обложку Steam для игры {game.Title}: {ex.Message}");
                try { if (File.Exists(destination) && new FileInfo(destination).Length == 0) File.Delete(destination); } catch { }
            }
        }));
    }

    private static string GetGameWord(int count) => count % 10 == 1 && count % 100 != 11 ? "игра" : count % 10 is >= 2 and <= 4 && count % 100 is not (>= 12 and <= 14) ? "игры" : "игр";

    private static string FormatDuration(long seconds)
    {
        var duration = TimeSpan.FromSeconds(Math.Max(0, seconds));
        if (duration.TotalDays >= 1) return $"{(int)duration.TotalDays} д {duration.Hours} ч";
        if (duration.TotalHours >= 1) return $"{(int)duration.TotalHours} ч {duration.Minutes} мин";
        return $"{duration.Minutes} мин";
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        _query = _query with { Search = sender.Text };
        _searchDebounceTimer.Stop();
        _searchDebounceTimer.Start();
    }

    private async void SearchDebounceTimer_Tick(object? sender, object e)
    {
        _searchDebounceTimer.Stop();
        await SavePreferencesAsync();
        if (PageTitle.Text == "Library" && GameDetailsPanel.Visibility != Visibility.Visible)
            await RefreshLibraryAsync();
    }

    private async void AllGames_Click(object sender, RoutedEventArgs e)
    {
        _query = _query with { Installed = null, FavoritesOnly = false };
        await SavePreferencesAsync();
        await RefreshLibraryAsync();
    }

    private async void Installed_Click(object sender, RoutedEventArgs e)
    {
        _query = _query with { Installed = true, FavoritesOnly = false };
        await SavePreferencesAsync();
        await RefreshLibraryAsync();
    }

    private async void Favorites_Click(object sender, RoutedEventArgs e)
    {
        _query = _query with { FavoritesOnly = true, Installed = null };
        await SavePreferencesAsync();
        await RefreshLibraryAsync();
    }

    private async Task RefreshGenreFilterAsync()
    {
        var selected = _query.Genre;
        var allGames = await _repository.GetAllAsync();
        var genres = allGames.Select(game => game.Genre)
            .Where(genre => !string.IsNullOrWhiteSpace(genre))
            .Select(genre => genre!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(genre => genre, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        var matchingGenre = selected is null
            ? null
            : genres.FirstOrDefault(x => x.Equals(selected, StringComparison.OrdinalIgnoreCase));
        if (selected is not null && matchingGenre is null)
            _query = _query with { Genre = null };

        _isUpdatingGenreFilter = true;
        try
        {
            GenreFilter.ItemsSource = new[] { "Все жанры" }.Concat(genres).ToArray();
            GenreFilter.SelectedItem = matchingGenre ?? "Все жанры";
        }
        finally { _isUpdatingGenreFilter = false; }
    }

    private async void GenreFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isReady || _isUpdatingGenreFilter || GenreFilter.SelectedItem is not string selected) return;
        _query = _query with { Genre = selected == "Все жанры" ? null : selected };
        await SavePreferencesAsync();
        await RefreshLibraryAsync();
    }

    private async void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isReady || PlatformFilter.SelectedItem is not ComboBoxItem item) return;
        _query = _query with { PlatformId = string.IsNullOrWhiteSpace(item.Tag?.ToString()) ? null : item.Tag.ToString() };
        await SavePreferencesAsync();
        await RefreshLibraryAsync();
    }

    private async void SortSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isReady || SortSelector.SelectedItem is not ComboBoxItem item) return;
        if (Enum.TryParse<GameSort>(item.Tag?.ToString(), out var sort))
        {
            _query = _query with { Sort = sort };
            await SavePreferencesAsync();
            await RefreshLibraryAsync();
        }
    }

    private async void ViewSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isReady) return;
        await SavePreferencesAsync();
        await RefreshLibraryAsync();
    }

    private async void ScanLaunchers_Click(object sender, RoutedEventArgs e)
    {
        var added = 0;
        var scanned = 0;
        var unavailable = new List<string>();
        var failures = new List<string>();
        ScanLaunchersButton.IsEnabled = false;
        ScanLaunchersButton.Content = "Поиск…";
        try
        {
            foreach (var integration in _integrations)
            {
                try
                {
                    var detection = await integration.DetectInstallationAsync();
                    if (!detection.IsInstalled)
                    {
                        unavailable.Add(integration.DisplayName);
                        continue;
                    }

                    await foreach (var discovered in integration.ScanGamesAsync())
                    {
                        scanned++;
                        if (await _libraryService.AddDiscoveredGameAsync(discovered)) added++;
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    failures.Add($"{integration.DisplayName}: {ex.Message}");
                }
            }

            await RefreshLibraryAsync();
            var detail = $"Проверено записей: {scanned}. Добавлено новых игр: {added}.";
            if (unavailable.Count > 0) detail += $"\nNot detected: {string.Join(", ", unavailable)}.";
            if (failures.Count > 0) detail += $"\n\nSome integrations failed:\n{string.Join("\n", failures)}";
            await ShowMessageAsync(failures.Count > 0 ? "Поиск завершён с предупреждениями" : "Поиск завершён", detail);
        }
        catch (OperationCanceledException)
        {
            await ShowMessageAsync("Поиск отменён", "Поиск игр был отменён.");
        }
        finally
        {
            ScanLaunchersButton.IsEnabled = true;
            ScanLaunchersButton.Content = "Найти игры";
        }
    }

    private async void AddGame_Click(object sender, RoutedEventArgs e)
    {
        var titleBox = new TextBox { PlaceholderText = "Название игры" };
        var pathBox = new TextBox { PlaceholderText = "Путь к исполняемому файлу (.exe)" };
        var browseButton = new Button { Content = "Выбрать файл игры", HorizontalAlignment = HorizontalAlignment.Left };
        browseButton.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileOpenPicker();
                picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;
                picker.FileTypeFilter.Add(".exe");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
                var file = await picker.PickSingleFileAsync();
                if (file is null) return;
                pathBox.Text = file.Path;
                if (string.IsNullOrWhiteSpace(titleBox.Text)) titleBox.Text = Path.GetFileNameWithoutExtension(file.Name);
            }
            catch (Exception ex)
            {
                await ShowMessageAsync("Не удалось открыть выбор файла", ex.Message);
            }
        };
        var panel = new StackPanel { Spacing = 10, Children = { titleBox, pathBox, browseButton } };
        var dialog = new ContentDialog
        {
            Title = "Добавление игры",
            Content = panel,
            PrimaryButtonText = "Добавить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (string.IsNullOrWhiteSpace(titleBox.Text))
        {
            await ShowMessageAsync("Укажите название игры", "Введите название игры.");
            return;
        }

        try
        {
            var path = string.IsNullOrWhiteSpace(pathBox.Text) ? null : Path.GetFullPath(pathBox.Text.Trim());
            if (path is not null && (!File.Exists(path) || !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase)))
            {
                await ShowMessageAsync("Файл игры не найден", "Выберите существующий файл .exe или оставьте поле пустым.");
                return;
            }

            var game = new Game(titleBox.Text, path, path is null ? null : Path.GetDirectoryName(path));
            game.SetInstallation(game.InstallDirectory, path is not null);
            await _repository.AddAsync(game);
            await RefreshLibraryAsync();
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось добавить игру", ex.Message);
        }
    }

    private async void SideNavigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (!_isReady || args.SelectedItem is not NavigationViewItem item) return;
        var tag = item.Tag?.ToString() ?? "Library";
        GameDetailsPanel.Visibility = Visibility.Collapsed;
        PageTitle.Text = tag switch { "Library" => "Библиотека", "Discover" => "Подборки", "Collections" => "Коллекции", "Statistics" => "Статистика", "News" => "Новости", _ => tag };
        PageSubtitle.Text = tag switch
        {
            "Library" => "Все ваши игры в одном месте.",
            "Collections" => "Соберите игры в удобные группы.",
            "Statistics" => "Игровое время и состав вашей библиотеки.",
            "Discover" => "Игры на основе ваших предпочтений.",
            "News" => "Официальные новости игр из вашей библиотеки Steam.",
            _ => $"Раздел «{tag}» пока находится в разработке."
        };
        var isLibrary = tag == "Library";
        var isDiscover = tag == "Discover";
        var isCollections = tag == "Collections";
        var isStatistics = tag == "Statistics";
        var isNews = tag == "News";
        SetLibraryChrome(isLibrary, isCollections, isNews);
        CollectionsPanel.Visibility = isCollections ? Visibility.Visible : Visibility.Collapsed;
        StatisticsPanel.Visibility = isStatistics ? Visibility.Visible : Visibility.Collapsed;
        NewsPanel.Visibility = isNews ? Visibility.Visible : Visibility.Collapsed;
        DiscoverPanel.Visibility = isDiscover ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Collapsed;
        if (isLibrary)
        {
            await RefreshLibraryAsync();
        }
        else if (isCollections)
        {
            GamesGrid.Visibility = Visibility.Collapsed;
            GamesList.Visibility = Visibility.Collapsed;
            GamesCompact.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Collapsed;
            await RefreshCollectionsAsync();
        }
        else if (isStatistics)
        {
            GamesGrid.Visibility = Visibility.Collapsed;
            GamesList.Visibility = Visibility.Collapsed;
            GamesCompact.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Collapsed;
            await RefreshStatisticsAsync();
        }
        else if (isNews)
        {
            GamesGrid.Visibility = Visibility.Collapsed;
            GamesList.Visibility = Visibility.Collapsed;
            GamesCompact.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Collapsed;
            await RefreshNewsAsync();
        }
        else if (isDiscover)
        {
            GamesGrid.Visibility = Visibility.Collapsed;
            GamesList.Visibility = Visibility.Collapsed;
            GamesCompact.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Collapsed;
            await RefreshDiscoverAsync();
        }
        else
        {
            GamesGrid.Visibility = Visibility.Collapsed;
            GamesList.Visibility = Visibility.Collapsed;
            GamesCompact.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Visible;
            EmptyTitle.Text = $"Раздел «{tag}» пока недоступен.";
            EmptyDescription.Text = "Этот раздел пока не реализован.";
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        GameDetailsPanel.Visibility = Visibility.Collapsed;
        SideNavigation.SelectedItem = null;
        PageTitle.Text = "Настройки";
        PageSubtitle.Text = "Параметры приложения и управление локальными данными.";
        SetLibraryChrome(false);
        CollectionsPanel.Visibility = Visibility.Collapsed;
        StatisticsPanel.Visibility = Visibility.Collapsed;
        NewsPanel.Visibility = Visibility.Collapsed;
        DiscoverPanel.Visibility = Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Visible;
        GamesGrid.Visibility = Visibility.Collapsed;
        GamesList.Visibility = Visibility.Collapsed;
        GamesCompact.Visibility = Visibility.Collapsed;
        EmptyState.Visibility = Visibility.Collapsed;
    }

    private async void ThemeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isReady) return;
        var theme = (ThemeSelector.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "System";
        ApplyTheme(theme);
        await SavePreferencesAsync();
    }

    private void ApplyTheme(string theme)
    {
        if (Content is not FrameworkElement root) return;
        root.RequestedTheme = theme switch
        {
            "Dark" => ElementTheme.Dark,
            "Light" => ElementTheme.Light,
            _ => ElementTheme.Default
        };
    }

    private Microsoft.UI.Xaml.Media.Brush GetThemeBrush(string key)
    {
        if (Content is FrameworkElement root)
        {
            var themeDictionary = Application.Current.Resources.ThemeDictionaries[root.ActualTheme.ToString()] as ResourceDictionary;
            if (themeDictionary is not null && themeDictionary.ContainsKey(key))
                return (Microsoft.UI.Xaml.Media.Brush)themeDictionary[key];
        }
        return (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[key];
    }

    private async void ExportDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"GameHub-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}"
        };
        picker.FileTypeChoices.Add("ZIP-архив", new List<string> { ".zip" });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        try
        {
            await _diagnosticsExportService.ExportAsync(file.Path);
            await ShowMessageAsync("Диагностика экспортирована", "Архив содержит журналы приложения и сведения о системе, но не библиотеку и не базу данных. Перед отправкой проверьте журналы на наличие локальных путей.");
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось экспортировать диагностику", ex.Message);
        }
    }

    private async void ExportLibrary_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"GameHub-library-{DateTime.Now:yyyyMMdd-HHmmss}"
        };
        picker.FileTypeChoices.Add("Таблица CSV", new List<string> { ".csv" });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        try
        {
            await _csvExportService.ExportAsync(file.Path);
            await ShowMessageAsync("Библиотека экспортирована", $"Данные игр GameHub экспортированы сюда:\n{file.Path}");
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Ошибка экспорта", ex.Message);
        }
    }

    private async void CreateBackup_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"GameHub-backup-{DateTime.Now:yyyyMMdd-HHmmss}"
        };
        picker.FileTypeChoices.Add("База данных SQLite", new List<string> { ".db" });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));

        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        try
        {
            await _backupService.CreateBackupAsync(file.Path);
            await ShowMessageAsync("Резервная копия создана", $"Резервная копия GameHub сохранена здесь:\n{file.Path}");
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось создать резервную копию", ex.Message);
        }
    }

    private async void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".db");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        var confirmation = new ContentDialog
        {
            Title = "Восстановить эту копию?",
            Content = "Текущая библиотека будет заменена выбранной копией. Сначала GameHub создаст резервную копию.",
            PrimaryButtonText = "Восстановить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot
        };
        if (await confirmation.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            var safetyBackup = await _backupService.RestoreBackupAsync(file.Path);
            await ShowMessageAsync("База данных восстановлена", $"Выбранная копия восстановлена. Предыдущая база сохранена здесь:\n{safetyBackup}");
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось восстановить базу", ex.Message);
        }
    }

    private async void GamesGrid_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not GamePresentation presentation) return;
        await ShowGameDetailsAsync(presentation.Game);
    }

    private async Task ShowGameDetailsAsync(Game game)
    {
        if (GameDetailsPanel.Visibility != Visibility.Visible)
        {
            _detailsReturnPageTitle = PageTitle.Text;
            _detailsReturnPageSubtitle = PageSubtitle.Text;
        }

        var integration = _integrations.FirstOrDefault(item =>
            item.PlatformId.Equals(game.PlatformId, StringComparison.OrdinalIgnoreCase));
        string? launchUri = null;
        if (game.IsInstalled && integration is not null && !string.IsNullOrWhiteSpace(game.PlatformGameId))
        {
            try { launchUri = await integration.GetLaunchUriAsync(game.PlatformGameId); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Не удалось определить способ запуска: {ex.Message}"); }
        }

        var executableAvailable = game.IsInstalled &&
            !string.IsNullOrWhiteSpace(game.ExecutablePath) && File.Exists(game.ExecutablePath);
        var canLaunch = executableAvailable || !string.IsNullOrWhiteSpace(launchUri);

        SetLibraryChrome(false);
        EmptyState.Visibility = Visibility.Collapsed;
        GamesGrid.Visibility = Visibility.Collapsed;
        GamesList.Visibility = Visibility.Collapsed;
        GamesCompact.Visibility = Visibility.Collapsed;
        CollectionsPanel.Visibility = Visibility.Collapsed;
        StatisticsPanel.Visibility = Visibility.Collapsed;
        NewsPanel.Visibility = Visibility.Collapsed;
        DiscoverPanel.Visibility = Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Collapsed;

        PageTitle.Text = "Об игре";
        PageSubtitle.Text = $"{game.Title}  ·  {FormatPlatformName(game.PlatformId)}  ·  {(game.IsInstalled ? "Установлена" : "Не установлена")}";
        GameDetailsPanel.Visibility = Visibility.Visible;
        GameDetailsPanel.Children.Clear();

        var page = new StackPanel { Spacing = 18, MaxWidth = 1120, HorizontalAlignment = HorizontalAlignment.Stretch };
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var backButton = new Button { Content = "←  Назад", Padding = new Thickness(14, 8, 14, 8) };
        backButton.Click += async (_, _) => await ReturnFromGameDetailsAsync();
        toolbar.Children.Add(backButton);
        toolbar.Children.Add(new Border { Width = 1, Height = 26, Background = GetThemeBrush("GameHubBorderBrush"), Margin = new Thickness(6, 0, 6, 0) });

        var editButton = new Button { Content = "Изменить…", Padding = new Thickness(14, 8, 14, 8) };
        editButton.Click += async (_, _) =>
        {
            await ShowGameEditorAsync(game);
            if (await _repository.GetByIdAsync(game.Id) is null)
            {
                await ReturnFromGameDetailsAsync();
                return;
            }
            await ShowGameDetailsAsync(game);
        };
        toolbar.Children.Add(editButton);

        var favoriteButton = new Button
        {
            Content = game.IsFavorite ? "Убрать из избранного" : "В избранное",
            Padding = new Thickness(14, 8, 14, 8)
        };
        favoriteButton.Click += async (_, _) =>
        {
            game.SetFavorite(!game.IsFavorite);
            await _repository.UpdateAsync(game);
            await ShowGameDetailsAsync(game);
        };
        toolbar.Children.Add(favoriteButton);

        if (canLaunch)
        {
            var playButton = new Button
            {
                Content = "Играть",
                Padding = new Thickness(18, 8, 18, 8),
                Background = GetThemeBrush("GameHubAccentBrush"),
                Foreground = GetThemeBrush("GameHubAccentForegroundBrush"),
                BorderThickness = new Thickness(0)
            };
            playButton.Click += async (_, _) => await LaunchGameFromDetailsAsync(game, executableAvailable, launchUri);
            toolbar.Children.Add(playButton);
        }
        page.Children.Add(toolbar);

        var hero = new Grid { ColumnSpacing = 24, Background = GetThemeBrush("GameHubPanelBrush") };
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var cover = new Image { Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill };
        if (!string.IsNullOrWhiteSpace(game.CoverPath) && File.Exists(game.CoverPath))
        {
            try { cover.Source = new BitmapImage(new Uri(game.CoverPath)); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Не удалось загрузить обложку игры: {ex.Message}"); }
        }
        var coverVisual = new Grid();
        coverVisual.Children.Add(new FontIcon
        {
            Glyph = "\uE7FC",
            FontSize = 38,
            Foreground = GetThemeBrush("GameHubIconMutedBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        coverVisual.Children.Add(cover);
        var coverBorder = new Border
        {
            Width = 220,
            Height = 286,
            CornerRadius = new CornerRadius(8),
            Background = GetThemeBrush("GameHubCoverBrush"),
            Child = coverVisual
        };
        hero.Children.Add(coverBorder);

        var heroInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 12 };
        heroInfo.Children.Add(DetailText(game.Title, 30, true, "GameHubTextBrush"));
        heroInfo.Children.Add(DetailText(game.Developer ?? "Разработчик не указан", 14, false, "GameHubSecondaryTextBrush"));
        var statusLine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        statusLine.Children.Add(DetailPill(FormatPlatformName(game.PlatformId)));
        statusLine.Children.Add(DetailPill(game.IsInstalled ? "Установлена" : "Не установлена"));
        if (game.IsFavorite) statusLine.Children.Add(DetailPill("В избранном"));
        heroInfo.Children.Add(statusLine);
        heroInfo.Children.Add(DetailText(game.Description ?? "Описание пока не добавлено.", 13, false, "GameHubSecondaryTextBrush"));
        var stats = new Grid { ColumnSpacing = 14, Margin = new Thickness(0, 8, 0, 0) };
        for (var i = 0; i < 3; i++) stats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stats.Children.Add(DetailMetric("ВРЕМЯ В ИГРЕ", FormatDuration(game.TotalPlaytimeSeconds)));
        var ratingLabel = game.UserRating is { } rating ? $"{rating}/10" : "Нет оценки";
        var ratingMetric = DetailMetric("ВАША ОЦЕНКА", ratingLabel);
        Grid.SetColumn(ratingMetric, 1);
        stats.Children.Add(ratingMetric);
        var lastPlayed = game.LastPlayedAtUtc is { } last ? last.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) : "Никогда";
        var recentMetric = DetailMetric("ПОСЛЕДНИЙ ЗАПУСК", lastPlayed);
        Grid.SetColumn(recentMetric, 2);
        stats.Children.Add(recentMetric);
        heroInfo.Children.Add(stats);
        Grid.SetColumn(heroInfo, 1);
        hero.Children.Add(heroInfo);
        page.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderBrush = GetThemeBrush("GameHubBorderBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(22),
            Child = hero
        });

        var information = new Grid { ColumnSpacing = 18, RowSpacing = 18 };
        information.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        information.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var metadata = new StackPanel { Spacing = 10 };
        metadata.Children.Add(DetailText("Информация об игре", 17, true, "GameHubTextBrush"));
        AddDetailValue(metadata, "Разработчик", game.Developer);
        AddDetailValue(metadata, "Издатель", game.Publisher);
        AddDetailValue(metadata, "Жанр", game.Genre);
        AddDetailValue(metadata, "Дата выхода", game.ReleaseDate?.ToString("d", CultureInfo.CurrentCulture));
        AddDetailValue(metadata, "Идентификатор платформы", game.PlatformId);
        var metadataCard = DetailCard(metadata);
        information.Children.Add(metadataCard);

        var installation = new StackPanel { Spacing = 10 };
        installation.Children.Add(DetailText("Установка и запуск", 17, true, "GameHubTextBrush"));
        AddDetailValue(installation, "Папка установки", game.InstallDirectory);
        AddDetailValue(installation, "Исполняемый файл", game.ExecutablePath);
        AddDetailValue(installation, "Рабочая папка", game.WorkingDirectory);
        AddDetailValue(installation, "Параметры запуска", game.LaunchArguments);
        var installationCard = DetailCard(installation);
        Grid.SetColumn(installationCard, 1);
        information.Children.Add(installationCard);
        page.Children.Add(information);

        if (string.IsNullOrWhiteSpace(game.Description))
        {
            page.Children.Add(DetailText("Добавьте описание, дату выхода, издателя и другие сведения через кнопку «Изменить…».", 12, false, "GameHubMutedBrush"));
        }

        GameDetailsPanel.Children.Add(new ScrollViewer
        {
            Content = page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
    }

    private async Task LaunchGameFromDetailsAsync(Game game, bool executableAvailable, string? launchUri)
    {
        try
        {
            var launch = executableAvailable
                ? await _gameLauncher.LaunchAsync(new LaunchRequest(
                    game.ExecutablePath!, game.WorkingDirectory ?? game.InstallDirectory, WindowsArgumentParser.Parse(game.LaunchArguments)))
                : await _gameLauncher.LaunchUriAsync(launchUri!);
            if (!launch.Started)
            {
                await ShowMessageAsync("Не удалось запустить игру", launch.Error ?? "Windows не смогла запустить игру.");
                return;
            }

            if (executableAvailable && launch.ProcessId is not null)
            {
                await _playSessionService.StartTrackingAsync(game.Id, launch.ProcessId.Value, launch.ProcessStartedAtUtc);
                await ShowMessageAsync("Игра запущена", $"Игра «{game.Title}» запущена. GameHub учитывает игровое время.");
            }
            else
            {
                await ShowMessageAsync("Запуск передан лаунчеру", $"Лаунчер получил команду запуска игры «{game.Title}». Учёт игрового времени для такого способа запуска пока недоступен.");
            }
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Ошибка запуска игры", ex.Message);
        }
    }

    private async Task ReturnFromGameDetailsAsync()
    {
        var target = _detailsReturnPageTitle;
        PageTitle.Text = target;
        PageSubtitle.Text = _detailsReturnPageSubtitle;
        GameDetailsPanel.Visibility = Visibility.Collapsed;
        var isLibrary = target == "Library";
        var isCollections = target == "Collections";
        var isStatistics = target == "Statistics";
        var isNews = target == "News";
        var isDiscover = target == "Discover";
        SetLibraryChrome(isLibrary, isCollections, isNews);
        CollectionsPanel.Visibility = isCollections ? Visibility.Visible : Visibility.Collapsed;
        StatisticsPanel.Visibility = isStatistics ? Visibility.Visible : Visibility.Collapsed;
        NewsPanel.Visibility = isNews ? Visibility.Visible : Visibility.Collapsed;
        DiscoverPanel.Visibility = isDiscover ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Collapsed;
        EmptyState.Visibility = Visibility.Collapsed;
        GamesGrid.Visibility = Visibility.Collapsed;
        GamesList.Visibility = Visibility.Collapsed;
        GamesCompact.Visibility = Visibility.Collapsed;

        if (isLibrary) await RefreshLibraryAsync();
        else if (isCollections) await RefreshCollectionsAsync();
        else if (isStatistics) await RefreshStatisticsAsync();
        else if (isNews) await RefreshNewsAsync();
        else if (isDiscover) await RefreshDiscoverAsync();
    }

    private TextBlock DetailText(string text, double size, bool strong, string brushKey) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = GetThemeBrush(brushKey),
        TextWrapping = TextWrapping.Wrap
    };

    private Border DetailPill(string text) => new()
    {
        Background = GetThemeBrush("GameHubCardBrush"),
        BorderBrush = GetThemeBrush("GameHubBorderBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(9, 5, 9, 5),
        Child = DetailText(text, 11, false, "GameHubSecondaryTextBrush")
    };

    private Border DetailMetric(string label, string value)
    {
        var content = new StackPanel { Spacing = 4 };
        content.Children.Add(DetailText(label, 10, true, "GameHubMutedBrush"));
        content.Children.Add(DetailText(value, 16, true, "GameHubTextBrush"));
        return new Border
        {
            Background = GetThemeBrush("GameHubCardBrush"),
            BorderBrush = GetThemeBrush("GameHubBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12),
            Child = content
        };
    }

    private Border DetailCard(UIElement content) => new()
    {
        Background = GetThemeBrush("GameHubPanelBrush"),
        BorderBrush = GetThemeBrush("GameHubBorderBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(18),
        Child = content
    };

    private void AddDetailValue(Panel panel, string label, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var group = new StackPanel { Spacing = 3 };
        group.Children.Add(DetailText(label, 10, true, "GameHubMutedBrush"));
        group.Children.Add(DetailText(value, 12, false, "GameHubSecondaryTextBrush"));
        panel.Children.Add(group);
    }

    private async Task ShowGameEditorAsync(Game game)
    {
        var platformIntegration = _integrations.FirstOrDefault(integration =>
            integration.PlatformId.Equals(game.PlatformId, StringComparison.OrdinalIgnoreCase));
        string? platformLaunchUri = null;
        if (game.IsInstalled && platformIntegration is not null && !string.IsNullOrWhiteSpace(game.PlatformGameId))
        {
            try { platformLaunchUri = await platformIntegration.GetLaunchUriAsync(game.PlatformGameId); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Не удалось определить ссылку запуска: {ex.Message}"); }
        }
        var canLaunchExecutable = game.IsInstalled && !string.IsNullOrWhiteSpace(game.ExecutablePath) && File.Exists(game.ExecutablePath);
        var canLaunch = canLaunchExecutable || !string.IsNullOrWhiteSpace(platformLaunchUri);
        var detailsChanged = false;
        var details = new StackPanel { Spacing = 9 };
        var coverStatus = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(game.CoverPath) ? "Обложка не выбрана." : Path.GetFileName(game.CoverPath),
            Foreground = GetThemeBrush("GameHubMutedBrush"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        var chooseCoverButton = new Button
        {
            Content = "Выбрать обложку…",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        chooseCoverButton.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileOpenPicker();
                picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
                picker.FileTypeFilter.Add(".png");
                picker.FileTypeFilter.Add(".jpg");
                picker.FileTypeFilter.Add(".jpeg");
                picker.FileTypeFilter.Add(".webp");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
                var file = await picker.PickSingleFileAsync();
                if (file is null) return;

                var extension = Path.GetExtension(file.Name).ToLowerInvariant();
                if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp"))
                    throw new InvalidOperationException("Выберите изображение PNG, JPG, JPEG или WEBP.");
                var imageInfo = new FileInfo(file.Path);
                if (!imageInfo.Exists || imageInfo.Length <= 0 || imageInfo.Length > 20 * 1024 * 1024)
                    throw new InvalidOperationException("Размер обложки должен быть от 1 байта до 20 МБ.");
                var coverDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GameHub", "covers");
                Directory.CreateDirectory(coverDirectory);
                var destination = Path.Combine(coverDirectory, $"{game.Id:N}{extension}");
                File.Copy(file.Path, destination, overwrite: true);
                game.SetCover(destination);
                await _repository.UpdateAsync(game);
                detailsChanged = true;
                coverStatus.Text = file.Name;
            }
            catch (Exception ex)
            {
                coverStatus.Text = $"Не удалось установить обложку: {ex.Message}";
            }
        };
        details.Children.Add(chooseCoverButton);
        if (!string.IsNullOrWhiteSpace(game.CoverPath))
        {
            var clearCoverButton = new Button
            {
                Content = "Убрать обложку",
                HorizontalAlignment = HorizontalAlignment.Left
            };
            clearCoverButton.Click += async (_, _) =>
            {
                try
                {
                    game.SetCover(null);
                    await _repository.UpdateAsync(game);
                    detailsChanged = true;
                    coverStatus.Text = "Обложка удалена.";
                }
                catch (Exception ex)
                {
                    coverStatus.Text = $"Не удалось удалить обложку: {ex.Message}";
                }
            };
            details.Children.Add(clearCoverButton);
        }
        details.Children.Add(coverStatus);

        var titleBox = new TextBox { Header = "Название игры", Text = game.Title, PlaceholderText = "Название игры" };
        var ratingSelector = new ComboBox { Header = "Ваша оценка", MinWidth = 180 };
        ratingSelector.Items.Add("Нет оценки");
        for (var rating = 0; rating <= 10; rating++) ratingSelector.Items.Add($"{rating} / 10");
        ratingSelector.SelectedIndex = (game.UserRating ?? -1) + 1;
        var developerBox = new TextBox { Header = "Developer", Text = game.Developer ?? string.Empty, PlaceholderText = "Название разработчика" };
        var publisherBox = new TextBox { Header = "Publisher", Text = game.Publisher ?? string.Empty, PlaceholderText = "Название издателя" };
        var genreBox = new TextBox { Header = "Genre", Text = game.Genre ?? string.Empty, PlaceholderText = "Жанр игры" };
        var descriptionBox = new TextBox
        {
            Header = "Описание",
            Text = game.Description ?? string.Empty,
            PlaceholderText = "Краткое описание",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 76
        };
        var executableBox = new TextBox { Header = "Executable path", Text = game.ExecutablePath ?? string.Empty, PlaceholderText = "Путь к .exe (необязательно)" };
        var workingDirectoryBox = new TextBox { Header = "Рабочая папка", Text = game.WorkingDirectory ?? string.Empty, PlaceholderText = "По умолчанию — папка установки" };
        var launchArgumentsBox = new TextBox { Header = "Параметры запуска", Text = game.LaunchArguments ?? string.Empty, PlaceholderText = "Необязательные параметры" };
        var metadataStatus = new TextBlock
        {
            Foreground = GetThemeBrush("GameHubMutedBrush"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        var saveMetadataButton = new Button
        {
            Content = "Сохранить изменения",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        saveMetadataButton.Click += async (_, _) =>
        {
            try
            {
                var executablePath = string.IsNullOrWhiteSpace(executableBox.Text) ? null : Path.GetFullPath(executableBox.Text.Trim());
                if (executablePath is not null && (!File.Exists(executablePath) || !Path.GetExtension(executablePath).Equals(".exe", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Укажите путь к существующему файлу .exe.");
                var workingDirectory = string.IsNullOrWhiteSpace(workingDirectoryBox.Text) ? null : Path.GetFullPath(workingDirectoryBox.Text.Trim());
                if (workingDirectory is not null && !Directory.Exists(workingDirectory))
                    throw new InvalidOperationException("Рабочая папка не существует.");

                game.Rename(titleBox.Text);
                game.SetMetadata(descriptionBox.Text, developerBox.Text, publisherBox.Text, genreBox.Text, game.ReleaseDate);
                game.SetUserRating(ratingSelector.SelectedIndex <= 0 ? null : ratingSelector.SelectedIndex - 1);
                game.SetLaunchConfiguration(executablePath, workingDirectory, launchArgumentsBox.Text);
                if (executablePath is not null)
                    game.SetInstallation(game.InstallDirectory ?? Path.GetDirectoryName(executablePath), true);
                await _repository.UpdateAsync(game);
                detailsChanged = true;
                metadataStatus.Text = "Изменения сохранены.";
            }
            catch (Exception ex)
            {
                metadataStatus.Text = $"Не удалось сохранить сведения: {ex.Message}";
            }
        };
        details.Children.Add(titleBox);
        details.Children.Add(developerBox);
        details.Children.Add(publisherBox);
        details.Children.Add(genreBox);
        details.Children.Add(ratingSelector);
        details.Children.Add(descriptionBox);
        details.Children.Add(executableBox);
        details.Children.Add(workingDirectoryBox);
        details.Children.Add(launchArgumentsBox);
        details.Children.Add(saveMetadataButton);
        details.Children.Add(metadataStatus);

        var availableCollections = await _collectionService.GetCollectionsAsync();
        if (availableCollections.Count > 0)
        {
            var collectionSelector = new ComboBox
            {
                ItemsSource = availableCollections,
                DisplayMemberPath = "Название",
                SelectedIndex = 0,
                MinWidth = 240
            };
            var collectionStatus = new TextBlock { Foreground = GetThemeBrush("GameHubMutedBrush"), FontSize = 11, TextWrapping = TextWrapping.Wrap };
            var addToCollectionButton = new Button { Content = "Добавить в коллекцию", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            addToCollectionButton.Click += async (_, _) => await AddGameToCollectionAsync(game, collectionSelector, collectionStatus);
            details.Children.Add(collectionSelector);
            details.Children.Add(addToCollectionButton);
            details.Children.Add(collectionStatus);
        }
        else
        {
            details.Children.Add(new TextBlock { Text = "Коллекций пока нет. Создайте её в разделе «Коллекции».", Foreground = GetThemeBrush("GameHubMutedBrush"), FontSize = 11 });
        }
        if (PageTitle.Text == "Collections" && CollectionsList.SelectedItem is CollectionPresentation currentCollection)
        {
            var removeFromCollectionButton = new Button { Content = "Убрать из этой коллекции", HorizontalAlignment = HorizontalAlignment.Left };
            removeFromCollectionButton.Click += async (_, _) => await RemoveGameFromCollectionAsync(game, currentCollection.Collection);
            details.Children.Add(removeFromCollectionButton);
        }
        details.Children.Add(new TextBlock { Text = game.PlatformId.ToUpperInvariant(), FontSize = 11, Foreground = GetThemeBrush("GameHubMutedBrush") });
        details.Children.Add(new TextBlock { Text = game.IsInstalled ? "Установлена" : "Не установлена" });
        details.Children.Add(new TextBlock { Text = $"Время в игре: {FormatDuration(game.TotalPlaytimeSeconds)}" });
        var correctionHoursBox = new TextBox { Header = "Добавить время · часы", Text = "1", Width = 150 };
        var correctionMinutesBox = new TextBox { Header = "Минуты", Text = "0", Width = 150 };
        var correctionStatus = new TextBlock
        {
            Foreground = GetThemeBrush("GameHubMutedBrush"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        var addManualTimeButton = new Button
        {
            Content = "Добавить игровое время вручную",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        addManualTimeButton.Click += async (_, _) =>
        {
            if (!int.TryParse(correctionHoursBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var hours) ||
                !int.TryParse(correctionMinutesBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
                hours is < 0 or > 87600 || minutes is < 0 or > 59 || (hours == 0 && minutes == 0))
            {
                correctionStatus.Text = "Укажите длительность: от 0 до 87 600 часов и от 0 до 59 минут.";
                return;
            }

            addManualTimeButton.IsEnabled = false;
            try
            {
                var seconds = checked((long)hours * 3600 + (long)minutes * 60);
                var endedAt = DateTimeOffset.UtcNow;
                await _playSessionService.AddManualCorrectionAsync(game.Id, endedAt.AddSeconds(-seconds), seconds);
                detailsChanged = true;
                correctionStatus.Text = $"Добавлено к игровому времени: {FormatDuration(seconds)}.";
                correctionHoursBox.IsEnabled = false;
                correctionMinutesBox.IsEnabled = false;
                addManualTimeButton.IsEnabled = false;
            }
            catch (Exception ex)
            {
                addManualTimeButton.IsEnabled = true;
                correctionStatus.Text = $"Не удалось добавить игровое время: {ex.Message}";
            }
        };
        details.Children.Add(correctionHoursBox);
        details.Children.Add(correctionMinutesBox);
        details.Children.Add(addManualTimeButton);
        details.Children.Add(correctionStatus);
        if (game.LastPlayedAtUtc is not null) details.Children.Add(new TextBlock { Text = $"Последний запуск: {game.LastPlayedAtUtc.Value.ToLocalTime():g}" });
        if (!string.IsNullOrWhiteSpace(game.InstallDirectory)) details.Children.Add(new TextBlock { Text = game.InstallDirectory, TextWrapping = TextWrapping.Wrap, FontSize = 11 });

        var removeFromLibraryRequested = false;
        ContentDialog dialog = null!;
        var removeFromLibraryButton = new Button
        {
            Content = "Удалить из библиотеки GameHub…",
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0)
        };
        removeFromLibraryButton.Click += (_, _) =>
        {
            removeFromLibraryRequested = true;
            dialog.Hide();
        };
        details.Children.Add(removeFromLibraryButton);

        dialog = new ContentDialog
        {
            Title = game.Title,
            Content = new ScrollViewer { Content = details, MaxHeight = 620, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = game.IsFavorite ? "Убрать из избранного" : "В избранное",
            SecondaryButtonText = canLaunch ? "Играть" : null,
            CloseButtonText = "Закрыть",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot
        };
        var result = await dialog.ShowAsync();
        if (removeFromLibraryRequested)
        {
            var openSessions = await _sessionRepository.GetOpenSessionsAsync();
            if (openSessions.Any(session => session.GameId == game.Id))
            {
                await ShowMessageAsync("Игра ещё запущена", "Закройте игру перед удалением из GameHub, чтобы завершить учёт игрового времени.");
                return;
            }

            var confirmation = new ContentDialog
            {
                Title = $"Удалить игру «{game.Title}» из GameHub?",
                Content = "Будет удалена запись из библиотеки, история игрового времени и принадлежность к коллекциям. Игра и её файлы не будут удалены.",
                PrimaryButtonText = "Удалить из библиотеки",
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = Content.XamlRoot
            };
            if (await confirmation.ShowAsync() == ContentDialogResult.Primary)
            {
                await _repository.RemoveAsync(game.Id);
                TryDeleteManagedCover(game.CoverPath);
                if (PageTitle.Text == "Collections") await RefreshCollectionsAsync();
                else if (PageTitle.Text == "Statistics") await RefreshStatisticsAsync();
                else if (PageTitle.Text == "Discover") await RefreshDiscoverAsync();
                else await RefreshLibraryAsync();
            }
            return;
        }
        if (detailsChanged)
        {
            if (PageTitle.Text == "Collections") await RefreshCollectionsAsync();
            else if (PageTitle.Text == "Statistics") await RefreshStatisticsAsync();
            else if (PageTitle.Text == "Discover") await RefreshDiscoverAsync();
            else await RefreshLibraryAsync();
        }
        if (result == ContentDialogResult.Primary)
        {
            game.SetFavorite(!game.IsFavorite);
            await _repository.UpdateAsync(game);
            if (PageTitle.Text == "Collections") await RefreshCollectionsAsync();
            else if (PageTitle.Text == "Statistics") await RefreshStatisticsAsync();
            else if (PageTitle.Text == "Discover") await RefreshDiscoverAsync();
            else await RefreshLibraryAsync();
        }
        else if (result == ContentDialogResult.Secondary)
        {
            var launch = canLaunchExecutable
                ? await _gameLauncher.LaunchAsync(new LaunchRequest(
                    game.ExecutablePath!, game.WorkingDirectory ?? game.InstallDirectory, WindowsArgumentParser.Parse(game.LaunchArguments)))
                : await _gameLauncher.LaunchUriAsync(platformLaunchUri!);
            if (!launch.Started)
            {
                await ShowMessageAsync("Не удалось запустить игру", launch.Error ?? "Windows не смогла запустить игру.");
            }
            else if (canLaunchExecutable && launch.ProcessId is not null)
            {
                try
                {
                    await _playSessionService.StartTrackingAsync(game.Id, launch.ProcessId.Value, launch.ProcessStartedAtUtc);
                    await ShowMessageAsync("Игра запущена", $"Игра «{game.Title}» запущена. GameHub будет учитывать время до её закрытия.");
                }
                catch (Exception trackingError)
                {
                    await ShowMessageAsync("Игра запущена, учёт времени недоступен", $"Игра «{game.Title}» запущена, но не удалось начать учёт времени: {trackingError.Message}");
                }
            }
            else
            {
                await ShowMessageAsync("Запуск передан лаунчеру", $"Лаунчер получил команду запуска игры «{game.Title}». Учёт игрового времени для такого способа запуска пока недоступен.");
            }
        }
    }

    private void SetLibraryChrome(bool visible, bool collections = false, bool news = false)
    {
        var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        SearchBox.Visibility = visibility;
        ScanLaunchersButton.Visibility = visibility;
        AddGameButton.Visibility = visibility;
        LibraryFiltersPanel.Visibility = visibility;
        LibrarySummaryPanel.Visibility = visibility;
        NewCollectionButton.Visibility = collections ? Visibility.Visible : Visibility.Collapsed;
        NewsRefreshButton.Visibility = news ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RefreshCollectionsAsync()
    {
        try
        {
            var selectedId = (CollectionsList.SelectedItem as CollectionPresentation)?.Collection.Id;
            var collections = await _collectionService.GetCollectionsAsync();
            var allLibraryGames = await _repository.GetAllAsync();
            CollectionLibraryGrid.ItemsSource = allLibraryGames
                .OrderBy(game => game.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(game => new GamePresentation(game))
                .ToArray();
            var presentations = new List<CollectionPresentation>();
            foreach (var collection in collections)
            {
                var games = await _collectionService.GetGamesAsync(collection.Id);
                presentations.Add(new CollectionPresentation(collection, games.Count));
            }
            CollectionsList.ItemsSource = presentations;
            DeleteCollectionButton.IsEnabled = false;
            CollectionGamesGrid.ItemsSource = null;
            CollectionGamesGrid.Visibility = Visibility.Collapsed;
            CollectionGamesEmpty.Text = collections.Count == 0
                ? "Коллекций пока нет. Создайте коллекцию, чтобы упорядочить игры."
                : "Выберите коллекцию, чтобы увидеть игры.";
            CollectionGamesEmpty.Visibility = Visibility.Visible;
            if (selectedId is not null)
                CollectionsList.SelectedItem = presentations.FirstOrDefault(x => x.Collection.Id == selectedId);
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось загрузить коллекции", ex.Message);
        }
    }

    private async Task RefreshDiscoverAsync()
    {
        try
        {
            var recommendations = await _recommendationService.GetRecommendationsAsync();
            DiscoverList.ItemsSource = recommendations
                .Select(item => new GamePresentation(item.Game, item.Reason))
                .ToArray();
            DiscoverStatus.Text = recommendations.Count == 0
                ? "Добавьте жанры, отметьте любимые игры или выставьте оценки — так рекомендации станут точнее."
                : $"Подобрано рекомендаций: {recommendations.Count}. Для каждой указана причина.";
        }
        catch (Exception ex)
        {
            DiscoverList.ItemsSource = Array.Empty<GamePresentation>();
            DiscoverStatus.Text = $"Не удалось загрузить рекомендации: {ex.Message}";
        }
    }

    private async void RefreshNews_Click(object sender, RoutedEventArgs e) => await RefreshNewsAsync();

    private async Task RefreshNewsAsync()
    {
        NewsRefreshButton.IsEnabled = false;
        NewsRefreshButton.Content = "Обновление…";
        NewsStatus.Text = "Загрузка новостей Steam…";
        try
        {
            var games = await _libraryService.GetGamesAsync(new LibraryQuery(Sort: GameSort.RecentlyPlayed));
            var steamGames = games.Count(game => game.PlatformId.Equals("steam", StringComparison.OrdinalIgnoreCase));
            var articles = await _newsService.GetLatestAsync(games);
            NewsList.ItemsSource = articles.Select(article => new NewsPresentation(article)).ToArray();
            if (steamGames == 0)
                NewsStatus.Text = "В библиотеке пока нет игр Steam. Выполните поиск игр.";
            else if (articles.Count == 0)
                NewsStatus.Text = "Свежих новостей нет. Проверьте подключение или попробуйте позже.";
            else
                NewsStatus.Text = $"Последние новости {articles.Count} игр из вашей библиотеки Steam. Нажмите на новость, чтобы открыть источник.";
        }
        catch (Exception ex)
        {
            NewsList.ItemsSource = Array.Empty<NewsPresentation>();
            NewsStatus.Text = $"Не удалось загрузить новости: {ex.Message}";
        }
        finally
        {
            NewsRefreshButton.IsEnabled = true;
            NewsRefreshButton.Content = "Обновить новости";
        }
    }

    private async void NewsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not NewsPresentation presentation) return;
        try
        {
            Process.Start(new ProcessStartInfo(presentation.Article.Url.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось открыть новость", ex.Message);
        }
    }

    private async Task RefreshStatisticsAsync()
    {
        try
        {
            var games = await _libraryService.GetGamesAsync(new LibraryQuery());
            StatsTotalGames.Text = games.Count.ToString();
            StatsInstalled.Text = games.Count(game => game.IsInstalled).ToString();
            StatsFavorites.Text = games.Count(game => game.IsFavorite).ToString();
            StatsPlaytime.Text = FormatDuration(games.Sum(game => game.TotalPlaytimeSeconds));

            var mostPlayed = games.Where(game => game.TotalPlaytimeSeconds > 0)
                .OrderByDescending(game => game.TotalPlaytimeSeconds)
                .Take(6)
                .Select(game => new StatLine(game.Title, FormatDuration(game.TotalPlaytimeSeconds)))
                .ToList();
            if (mostPlayed.Count == 0) mostPlayed.Add(new StatLine("Игровое время пока не учитывается", "—"));
            MostPlayedList.ItemsSource = mostPlayed;

            var platforms = games.GroupBy(game => game.PlatformId, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(group => group.Count())
                .Select(group => new StatLine(FormatPlatformName(group.Key), group.Count().ToString()))
                .ToList();
            if (platforms.Count == 0) platforms.Add(new StatLine("Платформ пока нет", "—"));
            PlatformStatsList.ItemsSource = platforms;
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось загрузить статистику", ex.Message);
        }
    }

    private static string FormatPlatformName(string platformId) => platformId.ToLowerInvariant() switch
    {
        "steam" => "Steam",
        "epic" => "Epic Games",
        "xbox" => "Xbox",
        "manual" => "Вручную",
        _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(platformId)
    };

    private async void CreateCollection_Click(object sender, RoutedEventArgs e)
    {
        var nameBox = new TextBox { PlaceholderText = "Название коллекции" };
        var descriptionBox = new TextBox { PlaceholderText = "Описание (необязательно)" };
        var content = new StackPanel { Spacing = 10, Children = { nameBox, descriptionBox } };
        var dialog = new ContentDialog
        {
            Title = "Создание коллекции",
            Content = content,
            PrimaryButtonText = "Создать",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            await _collectionService.CreateAsync(nameBox.Text, descriptionBox.Text);
            await RefreshCollectionsAsync();
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось создать коллекцию", ex.Message);
        }
    }

    private void CollectionLibraryGrid_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.FirstOrDefault() is not GamePresentation presentation) return;
        e.Data.SetText(presentation.Game.Id.ToString("D"));
        e.Data.RequestedOperation = DataPackageOperation.Copy;
    }

    private void CollectionsList_DragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.Text) &&
                              CollectionsList.SelectedItem is CollectionPresentation
            ? DataPackageOperation.Copy
            : DataPackageOperation.None;
    }

    private async void CollectionsList_Drop(object sender, DragEventArgs e)
    {
        if (CollectionsList.SelectedItem is not CollectionPresentation selected ||
            !e.DataView.Contains(StandardDataFormats.Text)) return;

        try
        {
            var value = await e.DataView.GetTextAsync();
            if (!Guid.TryParse(value, out var gameId)) return;
            var game = await _repository.GetByIdAsync(gameId);
            if (game is null) return;
            await _collectionService.AddGameAsync(selected.Collection.Id, game.Id);
            await RefreshCollectionsAsync();
            CollectionsList.SelectedItem = (CollectionsList.ItemsSource as IEnumerable<CollectionPresentation>)?
                .FirstOrDefault(item => item.Collection.Id == selected.Collection.Id);
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось добавить игру в коллекцию", ex.Message);
        }
    }

    private async void CollectionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CollectionsList.SelectedItem is not CollectionPresentation selected) return;
        try
        {
            DeleteCollectionButton.IsEnabled = true;
            var games = await _collectionService.GetGamesAsync(selected.Collection.Id);
            CollectionGamesGrid.ItemsSource = games.Select(game => new GamePresentation(game)).ToArray();
            CollectionGamesGrid.Visibility = games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            CollectionGamesEmpty.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CollectionGamesEmpty.Text = "Коллекция пуста. Добавьте игры из окна сведений об игре.";
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось открыть коллекцию", ex.Message);
        }
    }

    private async void DeleteCollection_Click(object sender, RoutedEventArgs e)
    {
        if (CollectionsList.SelectedItem is not CollectionPresentation selected) return;
        var confirm = new ContentDialog
        {
            Title = "Удалить коллекцию?",
            Content = $"Коллекция «{selected.Name}» будет удалена. Игры останутся в библиотеке.",
            PrimaryButtonText = "Удалить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            await _collectionService.DeleteAsync(selected.Collection.Id);
            await RefreshCollectionsAsync();
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось удалить коллекцию", ex.Message);
        }
    }

    private async Task AddGameToCollectionAsync(Game game, ComboBox selector, TextBlock status)
    {
        if (selector.SelectedItem is not GameCollection collection) return;
        try
        {
            await _collectionService.AddGameAsync(collection.Id, game.Id);
            status.Text = $"Добавлено в коллекцию «{collection.Name}».";
            if (PageTitle.Text == "Collections") await RefreshCollectionsAsync();
        }
        catch (Exception ex)
        {
            status.Text = ex.Message;
        }
    }

    private async Task RemoveGameFromCollectionAsync(Game game, GameCollection collection)
    {
        try
        {
            await _collectionService.RemoveGameAsync(collection.Id, game.Id);
            await RefreshCollectionsAsync();
        }
        catch (Exception ex)
        {
            await ShowMessageAsync("Не удалось убрать игру из коллекции", ex.Message);
        }
    }

    private static void TryDeleteManagedCover(string? coverPath)
    {
        if (string.IsNullOrWhiteSpace(coverPath)) return;
        try
        {
            var managedDirectory = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameHub", "covers"));
            var candidate = Path.GetFullPath(coverPath);
            var prefix = managedDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                         + Path.DirectorySeparatorChar;
            if (candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && File.Exists(candidate))
                File.Delete(candidate);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            System.Diagnostics.Debug.WriteLine($"Не удалось удалить файл обложки: {ex.Message}");
        }
    }

    public sealed record StatLine(string Title, string Value);

    public sealed class NewsPresentation
    {
        public NewsPresentation(NewsArticle article) => Article = article;
        public NewsArticle Article { get; }
        public string GameTitle => Article.GameTitle;
        public string Title => Article.Title;
        public string Summary => Article.Summary;
        public string PublishedLabel => Article.PublishedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        public string SourceLabel => Article.Source + "  ·  Открыть источник";
    }

    public sealed class CollectionPresentation
    {
        private readonly int _gameCount;
        public CollectionPresentation(GameCollection collection, int gameCount)
        {
            Collection = collection;
            _gameCount = gameCount;
        }
        public GameCollection Collection { get; }
        public string Name => Collection.Name;
        public string? Description => Collection.Description;
        public string GameCountLabel => $"{_gameCount} {(_gameCount == 1 ? "game" : "games")}";
    }

    public sealed class GamePresentation
    {
        private readonly string? _recommendationReason;
        public GamePresentation(Game game, string? recommendationReason = null)
        {
            Game = game;
            _recommendationReason = recommendationReason;
        }
        public Game Game { get; }
        public BitmapImage? CoverImage
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Game.CoverPath) || !File.Exists(Game.CoverPath)) return null;
                try { return new BitmapImage(new Uri(Game.CoverPath)); }
                catch { return null; }
            }
        }
        public string Title => Game.Title;
        public string Developer => Game.UserRating is { } rating
            ? $"{Game.Developer ?? "Разработчик не указан"}  ·  ★ {rating}/10"
            : Game.Developer ?? string.Empty;
        public string Subtitle => $"{FormatPlatformName(Game.PlatformId)}  ·  {(Game.IsInstalled ? "Установлена" : "Не установлена")}" + (Game.IsFavorite ? "  ·  В избранном" : string.Empty);
        public string Platform => FormatPlatformName(Game.PlatformId);
        public string Playtime => FormatDuration(Game.TotalPlaytimeSeconds);
        public string RecommendationReason => _recommendationReason ?? string.Empty;
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        var dialog = new ContentDialog { Title = title, Content = message, CloseButtonText = "ОК", XamlRoot = Content.XamlRoot };
        await dialog.ShowAsync();
    }
}
