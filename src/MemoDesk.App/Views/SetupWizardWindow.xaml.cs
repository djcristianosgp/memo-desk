using System.Collections.ObjectModel;
using System.Windows;
using MemoDesk.App.Services;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Security;

namespace MemoDesk.App.Views;

public partial class SetupWizardWindow : Window
{
    private static readonly string[] CategoryColors = ["#FEF08A", "#BAE6FD", "#BBF7D0", "#FBCFE8", "#DDD6FE"];

    private readonly ISettingsService _settingsService;
    private readonly ICategoryRepository _categoryRepo;
    private readonly ThemeService _themeService;
    private readonly ObservableCollection<Category> _categories = [];
    private int _step = 1;

    public SetupWizardWindow(
        ISettingsService settingsService,
        ICategoryRepository categoryRepo,
        ThemeService themeService)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _categoryRepo = categoryRepo;
        _themeService = themeService;

        CategoriesList.ItemsSource = _categories;
        UserNameBox.Text = string.IsNullOrWhiteSpace(settingsService.Current.UserName)
            ? Environment.UserName
            : settingsService.Current.UserName;

        Loaded += async (_, _) => await LoadCategoriesAsync();
    }

    private async Task LoadCategoriesAsync()
    {
        var cats = await _categoryRepo.GetAllAsync();
        _categories.Clear();
        foreach (var c in cats)
            _categories.Add(c);
    }

    private void OnThemeRadioChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        var pref = ThemeDarkRadio.IsChecked == true
            ? ThemePreference.Dark
            : ThemeSystemRadio.IsChecked == true
                ? ThemePreference.System
                : ThemePreference.Light;
        _themeService.ApplyTheme(pref);
    }

    private async void OnAddCategoryClick(object sender, RoutedEventArgs e)
    {
        var name = NewCategoryBox.Text.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (_categories.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            System.Windows.MessageBox.Show("Já existe uma categoria com esse nome.", "MemoDesk", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var cat = await _categoryRepo.CreateAsync(new Category
        {
            Name = name,
            ColorHex = CategoryColors[_categories.Count % CategoryColors.Length],
            SortOrder = _categories.Count + 1
        });
        _categories.Add(cat);
        NewCategoryBox.Clear();
    }

    private async void OnRemoveCategoryClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Guid id })
        {
            await _categoryRepo.DeleteAsync(id);
            var item = _categories.FirstOrDefault(c => c.Id == id);
            if (item is not null) _categories.Remove(item);
        }
    }

    private void OnPasswordToggleChanged(object sender, RoutedEventArgs e)
    {
        PasswordFieldsPanel.Visibility = EnablePasswordToggle.IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_step > 1)
        {
            _step--;
            UpdateStepUi();
        }
    }

    private async void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step == 1 && string.IsNullOrWhiteSpace(UserNameBox.Text))
        {
            System.Windows.MessageBox.Show("Informe um nome de usuário para continuar.", "MemoDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_step < 4)
        {
            _step++;
            UpdateStepUi();
            return;
        }

        // Step 4: Validate optional password and finish
        string? passwordHash = null;
        if (EnablePasswordToggle.IsChecked == true)
        {
            if (string.IsNullOrEmpty(PasswordBox1.Password))
            {
                System.Windows.MessageBox.Show("Digite uma senha ou desative a proteção por senha.", "MemoDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (PasswordBox1.Password != PasswordBox2.Password)
            {
                System.Windows.MessageBox.Show("As senhas digitadas não conferem.", "MemoDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            passwordHash = PasswordHasher.Hash(PasswordBox1.Password);
        }

        var settings = _settingsService.Current;
        settings.UserName = UserNameBox.Text.Trim();
        settings.Theme = _themeService.CurrentPreference;
        settings.NotesPasswordHash = passwordHash;
        settings.HasCompletedInitialSetup = true;
        await _settingsService.SaveAsync(settings);

        DialogResult = true;
        Close();
    }

    private void UpdateStepUi()
    {
        Step1Panel.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Step4Panel.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;

        BackButton.Visibility = _step > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Content = _step == 4 ? "Concluir" : "Próximo";
        StepSubtitleText.Text = _step switch
        {
            1 => "Passo 1 de 4 — Identificação do usuário",
            2 => "Passo 2 de 4 — Tema visual",
            3 => "Passo 3 de 4 — Categorias iniciais",
            _ => "Passo 4 de 4 — Senha para as notas"
        };
    }
}
