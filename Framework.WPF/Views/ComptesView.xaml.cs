using System.Windows.Controls;
using Framework.WPF.ViewModels;

namespace Framework.WPF.Views;

/// <summary>
/// Vue « Comptes ». Le mot de passe ne se lie jamais : deux propriétés attachées
/// (<see cref="Framework.WPF.Controls.ChampSecret"/>) font le pont, et le
/// ViewModel efface le champ en incrémentant <c>GenerationMotDePasse</c>.
/// </summary>
public partial class ComptesView : UserControl
{
    public ComptesView()
    {
        InitializeComponent();

        Loaded += async (sender, e) =>
        {
            if (DataContext is ComptesViewModel comptes)
            {
                await comptes.ChargerAsync();
            }
        };
    }
}
