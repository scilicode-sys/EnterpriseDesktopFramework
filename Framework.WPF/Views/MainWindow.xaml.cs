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

    /// <summary>Garde contre la boucle sélection du menu → ViewModel → sélection du menu.</summary>
    private bool _refletEnCours;

    public MainWindow(ShellViewModel shell)
    {
        InitializeComponent();

        _shell = shell;
        DataContext = shell;

        shell.PropertyChanged += OnShellPropertyChanged;
        Navigation.SelectionChanged += OnNavigationSelectionChanged;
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

            Navigation.MenuItems.Add(entree);
            _entrees[item.Cible] = entree;
        }

        refletSelection();
    }

    /// <summary>
    /// Le NavigationView ne laisse pas écrire sa sélection : on allume
    /// IsActive sur l'entrée visée. C'est aussi ce que fait un clic dans le menu.
    /// </summary>
    private void refletSelection()
    {
        if (_shell.ItemSelectionne is not { } courant
            || !_entrees.TryGetValue(courant.Cible, out var cible)
            || cible.IsActive)
        {
            return;
        }

        _refletEnCours = true;

        try
        {
            foreach (var entree in _entrees.Values)
            {
                entree.IsActive = ReferenceEquals(entree, cible);
            }
        }
        finally
        {
            _refletEnCours = false;
        }
    }

    private void OnNavigationSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_refletEnCours)
        {
            return;
        }

        if (Navigation.SelectedItem is NavigationViewItem { Tag: NavigationItem item })
        {
            _shell.NaviguerCommand.Execute(item);
        }
    }
}
