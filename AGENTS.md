# AGENTS.md — mémoire de projet (Entreprise Framework)

Résumé de référence pour éviter de ré-analyser le dépôt. En cas de doute : **le code a raison**, puis `Framework_Blueprint.md`, puis `documentation/`.

## Documentation obligatoire (`docs/index.html`)

- **Règle stricte, sans exception** : `docs/index.html` est le guide de référence du socle (architecture, mise en route PostgreSQL/migrations/premier compte, recette d'ajout d'une entité, conventions, pièges WPF-UI 4.3).
- Toute évolution **majeure** du framework se livre **dans le même commit** que la mise à jour de ce fichier : nouvelle brique ou contrat Core/Data/Common, nouvelle migration, nouvelle permission ou règle RBAC, changement de version (WPF-UI, EF Core, Npgsql, .NET), renommage de projet ou de dossier de réglages, nouveau piège corrigé, changement de commande ou de chemin (migrations, `settings.json`).
- Concrètement : ajuster la section concernée, l'en-tête (commit, versions), et ajouter le piège aux tables « Pièges WPF-UI » ou « Autres pièges » avec son symptôme exact. Vérifier les commandes et les chemins contre le code, jamais de mémoire.
- Un commit `feat(...)` ou `fix(...)` qui change le socle sans toucher `docs/index.html` est **incomplet** : le compléter avant de dire la tâche finie. Un simple correctif local d'écran (libellé, marge) n'exige pas la mise à jour ; un changement de mécanique, oui.
- `documentation/` reste le dossier historique (5 catégories, style `assets/doc.css`) ; `docs/index.html` est le fichier autonome à jour. En cas de divergence, corriger `docs/index.html` d'abord.

## Stack & architecture

- .NET 8 / WPF (net8.0-windows), solution `Framework.sln`, 5 projets.
- Sens des dépendances unique : `WPF → Common → Core` et `WPF → Data → Core`. Common et Data ne se référencent jamais.
- `Framework.Core` : net8.0, **zéro dépendance** (contrats + domaine). `Framework.Data` : net8.0, EF Core 9.0.10 + Npgsql 9.0.4, sans UI. `Framework.Common` : net8.0-windows, services transverses. `Framework.WPF` : shell + écrans (AssemblyName = `$(ProduitNom)` de `Directory.Build.props`). `Framework.Tests` : xUnit, 244 tests.
- **Identité produit (une seule source)** : `produit.json` à la racine (`nom`, `titre`, `editeur`, `baseParDefaut`, `cleLicence`) est lu par `ProduitIdentite` (`Framework.Core/Produit/`) : dossier `%LocalAppData%`/`%AppData%`, titres de fenêtres via `IdentiteUi` (`{x:Static}`), base proposée par l'assistant réseau, clé HMAC. `Directory.Build.props` porte `ProduitNom`/`ProduitTitre`/`ProduitEditeur`/`ProduitVersion` (nom d'assembly, `Product`, `Company`, `Version`) ; `ProduitIdentiteTests` vérifie que le `nom` et le nom d'assembly restent d'accord. Ne jamais recopier le nom du produit dans un fichier.
- DI : `Microsoft.Extensions.Hosting` (`Host.CreateDefaultBuilder`) + Serilog fichier. MVVM : `CommunityToolkit.Mvvm` (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`, `WeakReferenceMessenger`).
- UI : **WPF-UI (lepo.co) 4.3.0**, seule couche de style. `App.xaml` fusionne `ui:ThemesDictionary` (Theme=Light) + `ui:ControlsDictionary`, et rien d'autre. Aucun dictionnaire de thème maison, aucune couleur en dur.

## Briques prêtes

- **Core** : `IEntity` / `IAuditableEntity` / `ISoftDeletableEntity`, `IGenericRepository<T>` (`PagedAsync`), `PagedRequete<T>`, `IPagedResult<T>` / `PagedResult<T>`, `RechercheTexte` (casse + accents), `IUnitOfWork`, `INavigationService`, `IAuthService`, `IThemeService`, `IHorloge`, `ISettingsService`, `IAlertService`, `ILicenseService`, `ISyncNotificationService`, RBAC (`Droits`, `IMatriceRoles`, `MatriceRoles`, `MatriceParDefaut`, `IAutorisationService`), `PasswordHasher`, `SchemaNonInstalleException`, `ConflitEntrePostesException`.
- **Data** : `FrameworkDbContext` (clés `Id`, filtre global soft-delete, configurations par assembly, extension `unaccent`), `EntityBase` (GUID + audit + soft delete), `GenericRepository` (+ `FiltreTexte` : `unaccent` + `ILIKE` sur Npgsql, comparaison mémoire ailleurs), `UnitOfWork` (`ExecuteInTransactionAsync` sous `CreateExecutionStrategy`), `AuditSaveChangesInterceptor` (date + signe chaque écriture), `AuthService` (singleton, anti-force-brute 3 échecs → gel 60 s), `PostgresConnectionResolver` (source unique de la connexion), `PostgresSyncListener` (LISTEN/NOTIFY, backoff, anti-écho), `SyncNotifySql`, migrations `Initial` / `AuditEnBase` / `ConcurrenceOptimiste` / `RechercheSansAccent`, `DesignTimeDbContextFactory`, extensions `AddFrameworkData<TContext>()`.
- **Common** : `JsonSettingsService` (`%LocalAppData%\{App}\settings.json`), `EncryptionService` (AES-GCM + DPAPI), `HwidProvider`, `OfflineLicenseEngine` + `LicenseService` (HMAC, base32), `OnlineLicenseValidator`, `PdfReportService` (QuestPDF) + `RapportModele`, `CsvExportService`, `VelopackUpdateService`, `TelemetrySentry`, `GrowlAlertService`, `SystemHorloge`.
- **WPF** : `App.xaml.cs` = composition root (`AddFrameworkCommon` + `AddFrameworkData`, Velopack en 1re ligne, assistant réseau si poste non configuré, pont sync → `ExternalEntityChangedMessage`, bascule de fenêtres `Show` puis `Close`). **Base d'écran CRUD** : `CrudViewModelBase<TEntite, TLigne>` (chargement paginé, recherche, sélection, sauvegarde, suppression, `Peut`/`Exiger`, synchro LISTEN/NOTIFY avec nom de table déduit du modèle EF, messages) + contrôle `PageCrud` (`Framework.WPF/Controls/` : en-tête, recherche, `DataGrid`, pagination, carte de formulaire par `ContentPresenter`, colonnes via `ColonneCrud[]`) + `ChampSecret` (pont `PasswordBox` ↔ ViewModel sans `x:Name`). `ExempleViewModel` et `ComptesViewModel` en dérivent.
- `NavigationService` (pile de **types**, résolution DI à chaque visite), `ThemeService` (`ApplicationThemeManager` + `ApplicationAccentColorManager`), `ShellViewModel` (entrées filtrées par droits, seule singleton), `LoginWindow`, `MainWindow`, `ConnectionConfigWindow` en `ui:FluentWindow` + `ui:TitleBar`, écran de référence `ExempleView(Model)`, `ComptesView(Model)`, `DroitsView(Model)`, `ParametresView(Model)`, 5 converters.

## Conventions

- Tout est nommé en français (classes techniques exceptées : `EntityBase`, `GenericRepository`…) ; ViewModels/Views en suffixe anglais (`ExempleViewModel`, `ExempleView`).
- XAML : vue = `TabControl`-libre, `DataTemplate` implicite VM → View déclaré dans `App.xaml`, code-behind minimal (`DataContext`, chargement). Contrôles WPF-UI (`ui:Card`, `ui:Button Appearance="Primary|Transparent"`, `ui:TextBox`, `ui:PasswordBox`, `ui:InfoBar`, `ui:FontIcon`, `ui:DataGrid`) ; pas de `ui:ComboBox` ni `ui:CheckBox` en 4.3 — le `ComboBox`/`CheckBox` WPF reçoit le style Fluent par `ControlsDictionary`.
- Couleurs : uniquement les jetons Fluent en `DynamicResource` — `ApplicationBackgroundBrush`, `TextFillColorPrimaryBrush`, `TextFillColorSecondaryBrush`, `CardBackgroundFillColorDefaultBrush`, `CardStrokeColorDefaultBrush`, `AccentTextFillColorPrimaryBrush`, `TextOnAccentFillColorPrimaryBrush`, `SystemFillColorCriticalBrush`, `SystemFillColorSuccessBrush`, `SystemFillColorCautionBrush`.
- Toute écriture : `IServiceScopeFactory.CreateAsyncScope()` + `IUnitOfWork` par opération, `Exiger()` dans la commande et `Peut()` pour griser. Un écran de liste + formulaire dérive de `CrudViewModelBase` et ne réécrit pas cette mécanique ; il ne déclare que `TitreEcran`, les trois droits, `ChampsFiltrables`, `Projection`, `Tri`, `CreerEntite`/`Appliquer`/`ViderFormulaire` et `Valider`.
- Tout temps : `IHorloge`. Aucune couleur en dur : `DynamicResource Brush.*` présent dans Light **et** Dark. Aucun jargon technique à l'écran (phrases françaises), trame technique au journal Serilog.

## En cours / manquant

- **Non committé** (working tree) : `AuditSaveChangesInterceptor` + `AddFrameworkData` retravaillés (session lue par écriture via `Func<AppUser?>`, `IHorloge` injectée, `FabriqueContextePasserelle` pour un `TContext` dérivé) ; tests d'audit/comptes/concurrence/exemples ajustés ; nouveau `Framework.Tests/CadreDonnéesProduitTests.cs` non suivi.
- **Migration WPF-UI terminée (code)** : fenêtres en `ui:FluentWindow` + `ui:TitleBar`, menu latéral en `ui:NavigationView` (conteneurs `NavigationViewItem` fabriqués depuis `ShellViewModel.Items`, donc filtrés par droits ; sélection pilotée par `IsActive`, car `SelectedItem` est en lecture seule), toutes les vues en contrôles WPF-UI, anciens dictionnaires `Resources/Theme/*` supprimés. `ViewRenduTests` compose l'application de test avec les dictionnaires WPF-UI. Rendu visuel validé par l'exploitant le 10/12/2026.
- **Correctif navigation (working tree)** : le clic sur une entrée ne faisait rien, car `NavigationViewItem.OnClick` de WPF-UI 4.3 n'invoque la navigation que si `TargetPageType` est défini. `MainWindow.xaml.cs` branche désormais `Click` sur chaque élément → `ShellViewModel.NaviguerCommand`, et `IsActive` reflète `ItemSelectionne`. Ne pas revenir à `Navigation.SelectionChanged` sans définir `TargetPageType`.
- **Guide autonome** : `docs/index.html` (menu latéral, blocs copiables, autonome) ; il doit suivre chaque évolution majeure (voir règle en tête).
- **EF-12 livré (code)** : écran « Paramétrage » = `ParametresPosteViewModel` + `Views/ParametresView.xaml`, `DataTemplate` dans `App.xaml`, `NavigationItem` « Paramétrage » filtrée par `parametres.consulter`. Gates : `parametres.gerer` (thème, accent) et `licence.gerer` (activation, retrait).
- **P0 identité produit livrée** : `produit.json` + `Directory.Build.props` + `ProduitIdentite` (Core) + `IdentiteUi` (WPF). Supprimés : `App.NomApplication`, `App.CleLicenceDemo`, `DesignTimeDbContextFactory.NomApplicationParDefaut`, les titres `"Framework Desktop"` en XAML. `DesignTimeDbContextFactory` ne garde que la variable `FRAMEWORK_APP_NAME` (prioritaire) puis le `nom` de `produit.json`.
- **P2 base CRUD livrée** : `IPagedResult<T>`/`PagedResult<T>` + `PagedRequete<T>` (Core), `IGenericRepository.PagedAsync` (filtre SQL, tri serveur, `COUNT`, page hors bornes ramenée), `GenericRepository` + `Framework.Data/Recherche/FiltreTexte.cs` (`unaccent` + `ILIKE` sur PostgreSQL, `RechercheTexte.Contient` en mémoire), migration `RechercheSansAccent` (extension `unaccent`), `CrudViewModelBase<TEntite, TLigne>`, `Controls/PageCrud.xaml` + `ColonneCrud`, `ExempleViewModel`/`ExempleView` et `ComptesViewModel`/`ComptesView` migrés (plus de code dupliqué ; `NomTable` n'est plus une constante d'écran). Tests : `PaginationTests`, `CrudViewModelBaseTests`.
- **P1 canal de synchro livré** : le canal est la constante `SyncNotifySql.CanalParDefaut` (`framework_sync`), écrite par les triggers et écoutée par `PostgresSyncListener`. Retirés : `ISyncNotificationService.ChangerCanalAsync`, la clé `Sync.Channel` / `FrameworkDataOptions` (type supprimé, `AddFrameworkData()` sans argument), le champ et la commande « canal » de `ParametresPosteViewModel` (le canal reste affiché en lecture seule). Raison : un canal choisi par poste perdait les notifications sans aucune erreur.
- Corrigé : `ExempleViewModel` garde son message de fin de commande (`resultat` + `clore()` après rechargement).
- Reporté / connu : historique d'écriture ligne par ligne (journal) = P6 ; `ExempleEntity`/`ExempleView` à supprimer dans un produit dérivé.
- Aucun base réelle utilisée en test : EF InMemory + horloge pilotée. Ne pas ajouter `EnsureCreated` (base vide = pas de tables, l'assistant le dit).

## Pièges connus (déjà rencontrés)

- `AesGcm` : AAD en dernier argument.
- `SavingChanges` : marquer `IsModified = true`, sinon pas d'`UPDATE`.
- `EnableRetryOnFailure` ⇒ jamais de transaction manuelle.
- Une fenêtre WPF fermée ne se rouvre pas ⇒ fenêtres `Transient`.
- `AuthService` **singleton**, sinon droits refusés pour tous.
- `dotnet ef` : toujours `--project Framework.Data`, jamais `--startup-project`.
- Rendu WPF en test : thread STA, dictionnaires en `pack://`, `Window` jamais `Show()`.
- WPF-UI 4.3 : un `NavigationViewItem` sans `TargetPageType` ne déclenche ni `ItemInvoked` ni `SelectionChanged` — brancher `Click`. `SelectedItem`/`IsSelected` sont en lecture seule : écrire `IsActive`.
- `docs/index.html` n'est pas décoratif : un commit majeur sans sa mise à jour est refusé (règle en tête du fichier).
- Identité produit : `produit.json` (exécution) et `Directory.Build.props` (assembly) doivent donner le même nom — `ProduitIdentiteTests` le vérifie. Aucun titre ni nom de produit en dur dans un XAML ou un fichier `.cs`.
- `x:Static` dans un XAML (`IdentiteUi.Titre`) : la propriété est lue une fois au chargement du XAML, pas de liaison dynamique — suffisant pour un titre figé au démarrage.
- Canal de synchro : ne jamais le rendre réglable par poste. `LISTEN` et les triggers doivent parler du même nom, sinon la synchro meurt sans erreur ni log.
- Recherche d'écran : elle s'appuie sur l'extension PostgreSQL `unaccent` (migration `RechercheSansAccent`). Sur une base migrée avant P2, sans `dotnet ef database update`, la liste échoue avec `42883: function unaccent(text) does not exist`.
- `PageCrud` : pas de `x:Name` dans `ContenuFormulaire` (`MC3093`, portée de noms séparée) — pour un mot de passe, `ChampSecret.Valeur` / `ChampSecret.Jeton`. Les colonnes passent par `x:Array` de `ColonneCrud`.
