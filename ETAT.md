# État du projet

- **Commit** : f5a9aa2 → ce commit — diagnostics de connexion + export CSV générique
- **Fait** : LoginViewModel distingue panne réseau, migrations EF en attente (GetPendingMigrationsAsync) et erreur d'auth (DiagnosticConnexion) ; IEtatBase dans Core + EtatBase dans Data ; bouton « Exporter CSV » dans PageCrud + DroitExporter dérivé + ConstruireExportAsync ; Droits.ComptesExporter + MatriceParDefaut ; tests 256 verts ; docs/index.html à jour.
- **En attente humain** : vérifier à l'œil le bouton « Exporter CSV » dans PageCrud et le message de migration sur l'écran de connexion.
- **Reste** : aucune étape P5/P6 définie ; migration réelle non appliquée.
- **Commandes & Pièges** : build avec `-p:BaseOutputPath="C:/Users/Public/fwd-build/"` ; `dotnet ef database update --project Framework.Data` ; IEtatBase enregistré par AddFrameworkData.