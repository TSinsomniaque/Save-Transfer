# Save Transfer : code source (v1.5)

Application Windows en C# / WPF (.NET Framework 4.8). Le `.exe` produit marche sur Windows 10 et 11 sans rien installer.

## Compiler

1. Installe le SDK .NET 8 :
   ```powershell
   winget install Microsoft.DotNet.SDK.8
   ```
2. Dans ce dossier :
   ```powershell
   dotnet build -c Release
   ```
3. L'exe est dans `bin\Release\net48\SaveTransfer.exe`.

## Les fichiers

| Fichier | Rôle |
|---|---|
| `App.xaml` | Toute la DA : couleurs, police, boutons 3D en verre, onglets, listes |
| `MainWindow.xaml` / `.cs` | La fenêtre et ses 4 onglets (Transfert, Saves, Backups, Infos) |
| `SaveFinder.cs` | La recherche des saves : dossiers des runners, AmericasLauncher, raccourcis, recherche sur tous les disques |
| `SaveReader.cs` | La lecture des saves : progression, dernière mission, date |
| `SaveService.cs` | Le transfert, les copies de secours et la restauration |
| `CommunityService.cs` | L'onglet Saves : les saves AmericasLauncher en 1 clic et les liens LibertyCity |
| `NeonDialog.cs` | Les fenêtres de confirmation |
| `Assets/` | Le fond, l'icône, la photo du bouton Ko-fi, la police Anton et sa licence |

## Crédits

- Police Anton : The Anton Project Authors, SIL Open Font License 1.1 (`Assets/Fonts/Anton-OFL.txt`).
- Les emplacements des saves des runners et le format des en-têtes de save viennent de l'étude d'[AmericasLauncher](https://github.com/isaac-btw/AmericasLauncher).
- ☕ https://ko-fi.com/laminutecafe

