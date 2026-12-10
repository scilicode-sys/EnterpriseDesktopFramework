using System.IO;
using System.Windows;
using System.Windows.Media;
using Framework.Core.Settings;
using Framework.Core.Theming;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Framework.WPF.Services;

/// <summary>
/// Thème appliqué à chaud par WPF-UI : <see cref="ApplicationThemeManager"/>
/// remplace la palette Fluent, <see cref="ApplicationAccentColorManager"/>
/// pose la couleur d'accent. Les deux sont persistés dans les réglages du poste,
/// donc relus au démarrage.
/// </summary>
public sealed class ThemeService : IThemeService
{
    public const string CleTheme = "Theme.AppTheme";
    public const string CleCouleurAccente = "Theme.AccenteColor";

    public const string AccenteParDefaut = "#0E9384";

    private readonly ISettingsService _settings;
    private readonly ILogger<ThemeService> _logger;

    public AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

    public string AccentColor { get; private set; } = AccenteParDefaut;

    public event EventHandler<AppTheme>? ThemeChanged;

    public ThemeService(ISettingsService settings, ILogger<ThemeService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    public void ApplySavedSettings()
    {
        var theme = _settings.Get(CleTheme, AppTheme.Light);
        AccentColor = _settings.Get(CleCouleurAccente, AccenteParDefaut);

        AppliquerTheme(theme, enregistrer: false);
        AppliquerAccente();
    }

    public void SetTheme(AppTheme theme)
    {
        AppliquerTheme(theme, enregistrer: true);
        AppliquerAccente();
    }

    public void ToggleTheme()
        => SetTheme(CurrentTheme == AppTheme.Light ? AppTheme.Dark : AppTheme.Light);

    public void SetAccentColor(string hexColor)
    {
        AccentColor = hexColor;
        AppliquerAccente();
        _settings.Set(CleCouleurAccente, hexColor);
    }

    private void AppliquerTheme(AppTheme theme, bool enregistrer)
    {
        CurrentTheme = theme;

        // Le second argument applique aussi le fond « Mica » des fenêtres Fluent.
        ApplicationThemeManager.Apply(ThemeWpfUi(theme), WindowBackdropType.Mica, updateAccent: false);

        if (enregistrer)
        {
            _settings.Set(CleTheme, theme);
        }

        _logger.LogInformation("Thème appliqué : {Theme}.", theme);
        ThemeChanged?.Invoke(this, theme);
    }

    private void AppliquerAccente()
    {
        var couleur = lireCouleur(AccentColor) ?? lireCouleur(AccenteParDefaut);

        if (couleur is null)
        {
            return;
        }

        if (Application.Current?.Resources is null)
        {
            return;
        }

        ApplicationAccentColorManager.Apply(couleur.Value, ThemeWpfUi(CurrentTheme), systemGlassColor: true);
    }

    private Color? lireCouleur(string hexadecimal)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hexadecimal);
        }
        catch (FormatException)
        {
            _logger.LogWarning("Couleur d'accent illisible ({Accent}) : accent par défaut rendu.", hexadecimal);
            return null;
        }
    }

    private static ApplicationTheme ThemeWpfUi(AppTheme theme)
        => theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
}
