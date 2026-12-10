# AGENTS.md — mémoire de projet (Entreprise Framework)

Résumé de référence pour éviter de ré-analyser le dépôt. En cas de doute : **le code a raison**, puis `Framework_Blueprint.md`, puis `documentation/`.

## Stack & architecture

- .NET 8 / WPF (net8.0-windows), solution `Framework.sln`, 5 projets.
- Sens des dépendances unique : `WPF → Common → Core` et `WPF → Data → Core`. Common et Data ne se référencent jamais.
- `Framework.Core` : net8.0, **zéro dépendance** (contrats + domaine). `Framework.Data` : net8.0, EF Core 9.0.10 + Npgsql 9.0.4, sans UI. `Framework.Common` : net8.0-windows, services transverses. `Framework.WPF` : shell + écrans (AssemblyName `FrameworkDemo`). `Framework.Tests` : xUnit, ~213 tests.
- DI : `Microsoft.Extensions.Hosting` (`Host.CreateDefaultBuilder`) + Serilog fichier. MVVM : `CommunityToolkit.Mvvm` (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`, `WeakReferenceMessenger`).

## Briques prêtes

- **Core** : `IEntity` / `IAuditableEntity` / `ISoftDeletableEntity`, `IGenericRepository<T>`, `IUnitOfWork`, `INavigationService`, `IAuthService`, `IThemeService`, `IHorloge`, `ISettingsService`, `IAlertService`, `ILicenseService`, `ISyncNotificationService`, RBAC (`Droits`, `IMatriceRoles`, `MatriceRoles`, `MatriceParDefaut`, `IAutorisationService`), `PasswordHasher`, `SchemaNonInstalleException`, `ConflitEntrePostesException`.
- **Data** : `FrameworkDbContext` (clés `Id`, filtre global soft-delete, configurations par assembly), `EntityBase` (GUID + audit + soft delete), `GenericRepository`, `UnitOfWork` (`ExecuteInTransactionAsync` sous `CreateExecutionStrategy`), `AuditSaveChangesInterceptor` (date + signe chaque écriture), `AuthService` (singleton, anti-force-brute 3 échecs → gel 60 s), `PostgresConnectionResolver` (source unique de la connexion), `PostgresSyncListener` (LISTEN/NOTIFY, backoff, anti-écho), `SyncNotifySql`, migrations `Initial` / `AuditEnBase` / `ConcurrenceOptimiste`, `DesignTimeDbContextFactory`, extensions `AddFrameworkData<TContext>()`.
- **Common** : `JsonSettingsService` (`%LocalAppData%\{App}\settings.json`), `EncryptionService` (AES-GCM + DPAPI), `HwidProvider`, `OfflineLicenseEngine` + `LicenseService` (HMAC, base32), `OnlineLicenseValidator`, `PdfReportService` (QuestPDF) + `RapportModele`, `CsvExportService`, `VelopackUpdateService`, `TelemetrySentry`, `GrowlAlertService`, `SystemHorloge`.
- **WPF** : `App.xaml.cs` = composition root (`AddFrameworkCommon` + `AddFrameworkData`, Velopack en 1re ligne, assistant réseau si poste non configuré, pont sync → `ExternalEntityChangedMessage`, bascule de fenêtres `Show` puis `Close`). `NavigationService` (pile de **types**, résolution DI à chaque visite), `ThemeService` (Light.xaml / Dark.xaml + accent), `ShellViewModel` (sidebar filtrée par droits, seule singleton), `LoginWindow`, `MainWindow`, `ConnectionConfigWindow`, écran de référence `ExempleView(Model)`, écran `ComptesView(Model)`, écran `DroitsView(Model)`, 5 converters, `Resources/Theme/Controls.xaml`.

## Conventions

- Tout est nommé en français (classes techniques exceptées : `EntityBase`, `GenericRepository`…) ; ViewModels/Views en suffixe anglais (`ExempleViewModel`, `ExempleView`).
- XAML : vue = `TabControl`-libre, `DataTemplate` implicite VM → View déclaré dans `App.xaml`, code-behind minimal (`DataContext`, chargement). Styles par clés dans `Controls.xaml`.
- Toute écriture : `IServiceScopeFactory.CreateAsyncScope()` + `IUnitOfWork` par opération, `Exiger()` dans la commande et `Peut()` pour griser.
- Tout temps : `IHorloge`. Aucune couleur en dur : `DynamicResource Brush.*` présent dans Light **et** Dark. Aucun jargon technique à l'écran (phrases françaises), trame technique au journal Serilog.

## En cours / manquant

- **Non committé** (working tree) : `AuditSaveChangesInterceptor` + `AddFrameworkData` retravaillés (session lue par écriture via `Func<AppUser?>`, `IHorloge` injectée, `FabriqueContextePasserelle` pour un `TContext` dérivé) ; tests d'audit/comptes/concurrence/exemples ajustés ; nouveau `Framework.Tests/CadreDonnéesProduitTests.cs` non suivi.
- **EF-12 livré (code)** : écran « Paramétrage » = `ParametresPosteViewModel` + `Views/ParametresView.xaml`, `DataTemplate` dans `App.xaml`, `NavigationItem` « Paramétrage » filtrée par `parametres.consulter`. Gates : `parametres.gerer` (thème, accent, canal) et `licence.gerer` (activation, retrait). Canal de synchro modifiable à chaud : `ISyncNotificationService.ChangerCanalAsync` arrête puis relance `PostgresSyncListener` sur un jeton neuf ; le nom est validé (identifiant PostgreSQL) et le choix persisté sous `FrameworkDataOptions.CleReglageCanal` (`Sync.Channel`), relu au démarrage. Rendu visuel non vérifié par l'agent.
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
