#requires -Version 5.1
<#
.SYNOPSIS
    Crée un nouveau projet métier à partir de ce socle, dans un dossier séparé.

.DESCRIPTION
    Copie le dépôt sans .git, bin, obj ni .vs, puis :
      * réécrit produit.json (nom, titre, éditeur, base par défaut, nouvelle clé HMAC) ;
      * réécrit Directory.Build.props (nom d'assembly, titre, éditeur, version 0.1.0.0) ;
      * initialise un nouveau dépôt Git avec un commit initial.

    -SansDemo retire le module Exemples : entité, mapping, DbSet, droits, entrée
    de menu, vue, ViewModel et tests. Un bloc délimité par « // <demo> » et
    « // </demo> » est retiré des fichiers qui en portent un. La migration EF
    Core qui supprime la table Exemples est générée ensuite (dotnet ef requis).

    -RenommerProjets renomme les dossiers, fichiers .csproj/.sln et l'espace de
    noms Framework.* en <Nom>.*.

    Le script ne pousse rien et ne touche pas au dépôt d'origine.

.PARAMETER Nom
    Nom technique du produit (lettres et chiffres, commence par une lettre).
    Sert d'assembly, de dossier d'installation et de namespace (<Nom>.Core...).

.PARAMETER Titre
    Titre affiché dans les fenêtres. Par défaut : le nom.

.PARAMETER Editeur
    Éditeur des métadonnées. Par défaut : le nom.

.PARAMETER Dossier
    Dossier de destination. Par défaut : un dossier frère du socle, nommé <Nom>.
    Il doit être absent ou vide.

.PARAMETER SansDemo
    Retire l'écran et la table de démonstration « Exemples ».

.PARAMETER RenommerProjets
    Renomme Framework.* en <Nom>.* (dossiers, projets, solution, namespaces).

.EXAMPLE
    ./tools/nouveau-projet.ps1 -Nom "CabinetMedical" -Titre "Cabinet Médical" `
        -Dossier ..\CabinetMedical -SansDemo -RenommerProjets

.NOTES
    Prérequis : .NET 8 SDK, Git. Pour la migration de -SansDemo : dotnet-ef
    (`dotnet tool install --global dotnet-ef` versions 9.x).
    La documentation (docs/, documentation/) décrit le socle : relisez-la dans
    le nouveau projet, les noms d'exemple y restent ceux du socle.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,39}$')]
    [string]$Nom,

    [string]$Titre = '',

    [string]$Editeur = '',

    [string]$Dossier = '',

    [switch]$SansDemo,

    [switch]$RenommerProjets
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$utf8SansBom = New-Object System.Text.UTF8Encoding($false)
$source = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($Titre)) { $Titre = $Nom }
if ([string]::IsNullOrWhiteSpace($Editeur)) { $Editeur = $Nom }
if ([string]::IsNullOrWhiteSpace($Dossier)) {
    $Dossier = Join-Path (Split-Path -Parent $source) $Nom
}

$cible = if ([System.IO.Path]::IsPathRooted($Dossier)) {
    [System.IO.Path]::GetFullPath($Dossier)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path (Get-Location) $Dossier))
}
$sourceComplete = [System.IO.Path]::GetFullPath($source)
$separateur = [System.IO.Path]::DirectorySeparatorChar

if ($cible.TrimEnd($separateur) -eq $sourceComplete.TrimEnd($separateur)) {
    throw "Le dossier de destination est le socle lui-même : choisissez un autre dossier."
}
if ($cible.StartsWith($sourceComplete + $separateur, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Le dossier de destination est à l'intérieur du socle : choisissez un dossier voisin."
}
if ($sourceComplete.StartsWith($cible + $separateur, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Le socle est à l'intérieur du dossier de destination : choisissez un dossier voisin."
}
if (Test-Path -LiteralPath $cible) {
    if ((Get-ChildItem -LiteralPath $cible -Force | Measure-Object).Count -gt 0) {
        throw "Le dossier « $cible » existe et n'est pas vide."
    }
}

$horsCopie = @('.git', '.freebuff', 'bin', 'obj', '.vs', 'node_modules', 'TestResults')

Write-Host "[1/6] Copie du socle vers $cible"
New-Item -ItemType Directory -Force -Path $cible | Out-Null

$robocopy = @(
    $sourceComplete, $cible, '/E', '/NFL', '/NDL', '/NJH', '/NJS', '/NP',
    '/XD') + $horsCopie

& robocopy @robocopy | Out-Null
if ($LASTEXITCODE -ge 8) {
    throw "La copie a échoué (robocopy, code $LASTEXITCODE)."
}

function Ecrire-Texte([string]$chemin, [string]$contenu) {
    [System.IO.File]::WriteAllText($chemin, $contenu, $utf8SansBom)
}

function Lire-Texte([string]$chemin) {
    [System.IO.File]::ReadAllText($chemin)
}

# --- 2. Identité du produit -------------------------------------------------
Write-Host "[2/6] Identité du produit : $Nom"
$base = "${Nom}_Base"

$octets = New-Object byte[] 32
$generateur = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$generateur.GetBytes($octets)
$generateur.Dispose()
$cle = [Convert]::ToBase64String($octets).TrimEnd('=')

$produit = [ordered]@{
    nom            = $Nom
    titre          = $Titre
    editeur        = $Editeur
    baseParDefaut  = $base
    cleLicence     = $cle
}
Ecrire-Texte (Join-Path $cible 'produit.json') ($produit | ConvertTo-Json)

$propsChemin = Join-Path $cible 'Directory.Build.props'
$props = Lire-Texte $propsChemin
$props = $props -replace '<ProduitNom>.*?</ProduitNom>', "<ProduitNom>$Nom</ProduitNom>"
$props = $props -replace '<ProduitTitre>.*?</ProduitTitre>', "<ProduitTitre>$Titre</ProduitTitre>"
$props = $props -replace '<ProduitEditeur>.*?</ProduitEditeur>', "<ProduitEditeur>$Editeur</ProduitEditeur>"
$props = $props -replace '<ProduitVersion>.*?</ProduitVersion>', '<ProduitVersion>0.1.0.0</ProduitVersion>'
Ecrire-Texte $propsChemin $props

# --- 3. Retrait du module de démonstration ----------------------------------
if ($SansDemo) {
    Write-Host "[3/6] Retrait du module Exemples"

    $fichiersDemo = @(
        'Framework.Data/Entities/ExempleEntity.cs',
        'Framework.Data/Configurations/ExempleEntityConfiguration.cs',
        'Framework.WPF/Models/ExempleLigne.cs',
        'Framework.WPF/ViewModels/ExempleViewModel.cs',
        'Framework.WPF/Views/ExempleView.xaml',
        'Framework.WPF/Views/ExempleView.xaml.cs',
        'Framework.Tests/ExempleViewModelTests.cs'
    )

    foreach ($relatif in $fichiersDemo) {
        $chemin = Join-Path $cible $relatif
        if (Test-Path -LiteralPath $chemin) {
            Remove-Item -LiteralPath $chemin -Force
        }
    }

    # Blocs « // <demo> » ... « // </demo> » : DbSet, droits, matrice, registre,
    # tests de la vue et de l'écran. C'est le seul balisage à connaître.
    $motifBloc = [regex]'(?ms)^[ \t]*// <demo>\r?\n.*?^[ \t]*// </demo>\r?\n'
    $fichiersBalises = Get-ChildItem -LiteralPath $cible -Recurse -File -Include *.cs |
        Where-Object { $_.FullName -notmatch '\\(bin|obj|\.git|\.vs)\\' }

    foreach ($fichier in $fichiersBalises) {
        $texte = Lire-Texte $fichier.FullName
        $nouveau = $motifBloc.Replace($texte, '')
        if ($nouveau -ne $texte) {
            Ecrire-Texte $fichier.FullName $nouveau
        }
    }

    # Les migrations déjà livrées restent l'historique de la base : elles citent
    # encore l'entité retirée, c'est normal. Seul le code courant doit être propre.
    $restes = Get-ChildItem -LiteralPath $cible -Recurse -File |
        Where-Object {
            ($_.Extension -eq '.cs' -or $_.Extension -eq '.xaml') -and
            $_.FullName -notmatch '\\(bin|obj|\.git|\.vs|Migrations)\\' -and
            $_.FullName -notmatch '\\tools\\'
        } |
        Select-String -Pattern 'ExempleEntity|ExempleViewModel|ExempleView|ExempleLigne|Droits\.Exemples'

    if ($restes) {
        throw "Le module Exemples laisse des références :`n$($restes | Out-String)"
    }

    Write-Host "       Migration de suppression de la table Exemples"
    $projetDonnees = Join-Path $cible 'Framework.Data/Framework.Data.csproj'
    $dotnetEf = $false
    try {
        & dotnet ef --version 2>&1 | Out-Null
        $dotnetEf = ($LASTEXITCODE -eq 0)
    }
    catch {
        $dotnetEf = $false
    }

    if ($dotnetEf) {
        # Aucune connexion n'est ouverte pour générer la migration : la fabrique
        # de conception lit cette variable au lieu du settings.json du poste.
        $env:FRAMEWORK_POSTGRES = "Host=localhost;Database=$base;Username=postgres;Password=postgres"
        try {
            & dotnet ef migrations add SuppressionDemo --project $projetDonnees --output-dir Migrations
            if ($LASTEXITCODE -ne 0) {
                Write-Warning "La migration n'a pas été générée. Relancez : dotnet ef migrations add SuppressionDemo --project `"$projetDonnees`""
            }
        }
        finally {
            Remove-Item Env:FRAMEWORK_POSTGRES -ErrorAction SilentlyContinue
        }
    }
    else {
        Write-Warning "dotnet-ef absent : générez la migration vous-même (dotnet tool install --global dotnet-ef, puis dotnet ef migrations add SuppressionDemo --project `"$projetDonnees`")."
    }
}

# --- 4. Renommage des projets ----------------------------------------------
if ($RenommerProjets) {
    Write-Host "[4/6] Renommage Framework.* -> $Nom.*"

    $suffixes = @('Core', 'Data', 'Common', 'WPF', 'Tests')

    foreach ($suffixe in $suffixes) {
        $ancienDossier = Join-Path $cible "Framework.$suffixe"
        $nouveauDossier = Join-Path $cible "$Nom.$suffixe"

        if (Test-Path -LiteralPath $ancienDossier) {
            Move-Item -LiteralPath $ancienDossier -Destination $nouveauDossier

            $ancienProjet = Join-Path $nouveauDossier "Framework.$suffixe.csproj"
            if (Test-Path -LiteralPath $ancienProjet) {
                Rename-Item -LiteralPath $ancienProjet -NewName "$Nom.$suffixe.csproj"
            }
        }
    }

    $solution = Join-Path $cible 'Framework.sln'
    if (Test-Path -LiteralPath $solution) {
        Rename-Item -LiteralPath $solution -NewName "$Nom.sln"
    }

    $motifNom = 'Framework(?=\.)'
    $aRenommer = Get-ChildItem -LiteralPath $cible -Recurse -File -Include *.cs, *.xaml, *.csproj, *.sln, *.props, *.ps1 |
        Where-Object { $_.FullName -notmatch '\\(bin|obj|\.git|\.vs)\\' }

    foreach ($fichier in $aRenommer) {
        $texte = Lire-Texte $fichier.FullName
        $nouveau = [regex]::Replace($texte, $motifNom, $Nom)
        if ($nouveau -ne $texte) {
            Ecrire-Texte $fichier.FullName $nouveau
        }
    }
}
else {
    Write-Host "[4/6] Noms de projets conservés (Framework.*)"
}

# --- 5. Dépôt Git -----------------------------------------------------------
Write-Host "[5/6] Dépôt Git et commit initial"
Push-Location $cible
try {
    & git init -q
    if ($LASTEXITCODE -ne 0) { throw "git init a échoué." }

    & git add -A
    if ($LASTEXITCODE -ne 0) { throw "git add a échoué." }

    & git commit -q -m "chore: socle initial pour $Titre"
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Le commit initial a échoué : renseignez git user.name / user.email, puis « git commit -m 'socle initial' »."
    }
}
finally {
    Pop-Location
}

# --- 6. Résumé --------------------------------------------------------------
$projetSolution = if ($RenommerProjets) { "$Nom.sln" } else { 'Framework.sln' }
$projetDonneesFinal = if ($RenommerProjets) { "$Nom.Data/$Nom.Data.csproj" } else { 'Framework.Data/Framework.Data.csproj' }

Write-Host "[6/6] Terminé : $cible"
Write-Host ""
Write-Host "Étapes suivantes :"
Write-Host "  cd `"$cible`""
Write-Host "  dotnet build $projetSolution"
Write-Host "  dotnet test $projetSolution"
Write-Host "  dotnet run --project $(if ($RenommerProjets) { "$Nom.WPF" } else { 'Framework.WPF' })"
Write-Host "  dotnet ef database update --project $projetDonneesFinal"
Write-Host ""
Write-Host "Produit : $Titre ($Editeur) — base par défaut « $base », clé HMAC neuve dans produit.json."
if (-not $SansDemo) {
    Write-Host "L'écran Exemples est conservé : retirez-le plus tard avec les blocs « // <demo> »."
}
