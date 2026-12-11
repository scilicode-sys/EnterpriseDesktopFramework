# État du projet

- **Commit** : b698015 — navigation WPF corrigée (DataTemplateKey) après diagnostics de connexion + export CSV
- **Fait** :
  - Navigation : `EnregistrerTemplates()` dans `Framework.WPF/App.xaml.cs` enregistre chaque `DataTemplate` sous `new DataTemplateKey(ecran.ViewModelType)`. Avant, la clé brute du type était utilisée : le shell affichait le nom complet du ViewModel au lieu de la vue. Test de rendu ajouté.
  - Diagnostics de connexion : `LoginViewModel` distingue panne réseau, migrations EF en attente (`GetPendingMigrationsAsync`) et erreur d'authentification (`DiagnosticConnexion`). `IEtatBase` dans Core, `EtatBase` dans Data.
  - Export CSV : bouton « Exporter CSV » dans `PageCrud`, `DroitExporter` dérivé du droit de consultation, `ConstruireExportAsync`, `Droits.ComptesExporter` + `MatriceParDefaut`.
  - Qualité : build 0 erreur / 0 avertissement, 256 tests verts. `docs/index.html` à jour.
- **En attente humain** :
  - Vérifier à l'œil la navigation (les vues s'affichent, plus le nom du ViewModel), le bouton « Exporter CSV » et le message de migration sur l'écran de connexion.
  - Appliquer les migrations sur une base réelle : `dotnet ef database update --project Framework.Data`.
- **Reste** : aucune étape P5/P6 définie. Rien de poussé sur GitHub : `main` est en avance de 11 commits sur `origin/main`.
- **Commandes & Pièges** :
  - Build avec `-p:BaseOutputPath="C:/Users/Public/fwd-build/"` (sinon `MSB3027` si FrameworkDemo tourne).
  - `dotnet ef database update --project Framework.Data` ; jamais `--startup-project`.
  - `IEtatBase` est enregistré par `AddFrameworkData`.
  - Une clé de `DataTemplate` implicite est un `DataTemplateKey`, pas le type brut.
