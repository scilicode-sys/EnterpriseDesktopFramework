using System.Windows.Controls;
using Framework.WPF.ViewModels;

namespace Framework.WPF.Views;

/// <summary>Vue du paramétrage du poste ; le DataContext vient du shell, jamais du constructeur.</summary>
public partial class ParametresView : UserControl
{
    public ParametresView()
    {
        InitializeComponent();

        Loaded += async (sender, e) =>
        {
            if (DataContext is ParametresPosteViewModel parametres)
            {
                await parametres.ChargerAsync();
            }
        };
    }
}
