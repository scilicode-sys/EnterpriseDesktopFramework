using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Framework.WPF.Models;
using Framework.WPF.ViewModels;
using Wpf.Ui.Controls;

namespace Framework.WPF.Views;

/// <summary>
/// Shell principal. Le menu latéral WPF-UI est reconstruit à chaque changement
/// de session : la liste filtrée vit dans le ViewModel, la vue n'en fabrique
/// que les conteneurs.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly ShellViewModel _shell;
    private readonly Dictionary<Type, NavigationViewItem> _entrees = new();

    public MainWindow(ShellViewModel shell)
    {
        InitializeComponent();

        _shell = shell;
        DataContext = shell;

        shell.PropertyChanged += OnShellPropertyChanged;
        Loaded += (sender, e) => reconstruireMenu();
    }

    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.Items):
                reconstruireMenu();
                break;

            case nameof(ShellViewModel.ItemSelectionne):
                refletSelection();
                break;
        }
    }

    private void reconstruireMenu()
    {
        Navigation.MenuItems.Clear();
        _entrees.Clear();

        foreach (var item in _shell.Items)
        {
            var entree = new NavigationViewItem
            {
                Content = item.Libelle,
                Tag = item,

                // Les glyphes du ViewModel restent des caractères Segoe MDL2.
                Icon = new FontIcon
                {
                    Glyph = item.Glyph,
                    FontFamily = new FontFamily("Segoe MDL2 Assets"),
                },
            };

            // Sans TargetPageType, le NavigationViewItem ne déclenche aucune
            // navigation WPF-UI : c'est ce clic qui porte la navigation du shell.
            entree.Click += OnEntreeClick;

            Navigation.MenuItems.Add(entree);
            _entrees[item.Cible] = entree;
        }

        refletSelection();
    }

    /// <summary>
    /// La sélection WPF-UI ne sert que de reflet : elle n'est pas écrite ici,
    /// on allume IsActive sur l'entrée du ViewModel courant.
    /// </summary>
    private void refletSelection()
    {
        if (_shell.ItemSelectionne is not { } courant
            || !_entrees.TryGetValue(courant.Cible, out var cible))
        {
            return;
        }

        foreach (var entree in _entrees.Values)
        {
            entree.IsActive = ReferenceEquals(entree, cible);
        }
    }

    private void OnEntreeClick(object sender, RoutedEventArgs e)
    {
        if (sender is NavigationViewItem { Tag: NavigationItem item })
        {
            _shell.NaviguerCommand.Execute(item);
        }
    }
}
