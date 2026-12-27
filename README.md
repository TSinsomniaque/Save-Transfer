# Save Transfer 1.6

Transfère ta progression entre deux builds sous Windows 10 ou 11. Save Transfer recherche les dossiers de sauvegarde et conserve une copie de la destination si elle contient déjà des fichiers.

## Télécharger

| Choix | Contenu |
| --- | --- |
| [SaveTransfer.exe](https://github.com/TSinsomniaque/Save-Transfer/releases/download/v1.6/SaveTransfer.exe) | Application Windows prête à lancer, sans installation |
| [ZIP portable](https://github.com/TSinsomniaque/Save-Transfer/releases/download/v1.6/Save-Transfer-v1.6.zip) | Le même exécutable seul, à extraire |
| [Code source ZIP](https://github.com/TSinsomniaque/Save-Transfer/archive/refs/tags/v1.6.zip) | Projet C# / WPF, ressources, tests et [guide de compilation](Source/COMPILER.md) |

L’application affiche **SAVE TRANSFER**. Elle utilise .NET Framework 4.8. Aucun launcher ni fichier du jeu n’est inclus.

## Transférer une partie

1. Lance une première fois le build d’arrivée et crée une sauvegarde pour que son dossier existe. Ferme ensuite le jeu et les launchers.
2. Ouvre **SaveTransfer.exe** et choisis **TRANSFERT**. Clique sur **Actualiser**.
3. Dans **SAVE DE DÉPART**, sélectionne la partie à conserver. Compare la date, la progression et le chemin quand ils sont affichés.
4. Dans **SAVE D’ARRIVÉE**, choisis le dossier de l’autre build. **Son contenu sera remplacé.** Vérifie que les deux chemins sont différents et garde une copie personnelle de tes saves importantes.
5. Clique sur **TRANSFÉRER**, vérifie le récapitulatif et confirme. Attends la fin du transfert avant de relancer le build d’arrivée. Vérifie que la partie se charge.

**Exemple pour passer de SHADDER à Dagorhir** — Sélectionne SHADDER au départ et Dagorhir à l’arrivée. Si Dagorhir utilise le mode portable, choisis le dossier `saves` à côté de `dagorhir.exe`.

## Détection de LMB (Larp More Better)

La version 1.6 repère `larp-launcher.exe` via les raccourcis, les processus ouverts et la recherche sur les disques locaux et amovibles. Au premier lancement, laisse la recherche en arrière-plan se terminer. Après un déplacement ou une nouvelle installation, clique sur **Actualiser** pour relancer la recherche.

Une installation sans sauvegarde apparaît avec son chemin. Crée une première sauvegarde dans LMB, ferme le jeu et le launcher puis clique sur **Actualiser**. Choisis ensuite la ligne LMB correspondant au bon dossier. Le nom **Vodka** désigne aussi le dossier `app.skuza.vodka`.

## Si le dossier manque

Clique sur **PARCOURIR** et sélectionne directement le dossier `saves` du profil voulu, souvent situé dans `data\<ID du jeu>\saves`. Si la recherche trouve plusieurs profils ou atteint sa limite, choisis le sous-dossier exact. Pour Dagorhir, vérifie aussi `%LOCALAPPDATA%\dagorhir\saves`. Si les deux builds utilisent le même dossier partagé, inutile de copier la sauvegarde sur elle-même.

## Restaurer la partie précédente

Ferme le jeu, ouvre **BACKUPS**, sélectionne la copie correspondant au bon chemin et à la bonne date puis clique sur **RESTAURER**. Les archives locales se trouvent dans `%LOCALAPPDATA%\SaveTransfer\backups`. Une destination initialement vide ne génère pas de copie.

## Launchers et builds

Le [catalogue](Catalogue.tsv) recense 45 projets du [suivi actiVIty](https://activity.wtf/builds). Le programme utilise les noms des dossiers, les chemins connus et la structure des sauvegardes. Une entrée au catalogue ne garantit ni la détection de chaque installation ni la compatibilité des formats entre versions.

| A | B | C |
|---|---|---|
| [bandaid](https://github.com/dasidk/bandaid) | [larpcity](https://github.com/gamingwithhomie/larp) | ReVIve |
| [clancy-larp](https://github.com/ka1qux/clancy-larp) | [LarpRTX](https://github.com/cixxwastaken/larp-rtx) | [SHADDER](https://github.com/shadder6/SHADDER) |
| CNF | [Leila](https://github.com/tshadofr/Leila) | [Shiraz](https://github.com/2archiver/Shiraz) |
| Coroq | [Luna](https://github.com/ScikuVRC/project-luna) | [tequila](https://github.com/recompdev/tequila) |
| [Dagorhir](https://github.com/dagorhir-larpiest/dagorhir) | mandy | [Valkyrie](https://github.com/MasterProgramX/valkyrie) |
| Darner | [MiniXS](https://github.com/Androtim/MiniXS) | Vertex |
| [DropItLikeItsHot](https://github.com/RicerBoy/DropItLikeItsHot) | [Miranda](https://github.com/OBERON-gg/miranda) | ViceBar |
| [foxhound](https://github.com/readmet3xt-lab/foxhound) | [mothercore](https://github.com/motherforge/mothercore) | [VIcious Cycle](https://github.com/BvtterFvcker/VIcious-Cycle) |
| [funk-larp](https://github.com/funkyraptorzz/funk-larp) | mythical - larp | [victory-lowmem](https://github.com/lmaoroflexe/victory-lowmem) |
| GIMZZY (4.7 update) | OceanDrive | [VIctory-MA](https://github.com/MahanYTT/VIctory-MA) |
| [hyphen](https://github.com/fxceless/victory-fork) | [PegasusVI](https://github.com/HellzYeahh/PegasusVI) | [VIctory-RTX3050-4gb](https://github.com/ImTaneax/VIctory-RTX3050-4gb) |
| JAXE | [Project Echidna](https://github.com/fauxn9/Project-Echidna) | [VIctory-xmem](https://github.com/lobomfz/VIctory-xmem) |
| [Kaixabank](https://github.com/kaix777/kaixabank) | [qfv](https://github.com/lewisdoesstuff/qfv) | [VIgilante](https://github.com/vi-gilante/vigilante) |
| larp-more-better | [RAFx NVIDIA](https://github.com/FaelSemW/Rafx-Nvidia) | [VIvidia](https://github.com/RedLightDOWN/VIvidia) |
| [LarpCeption](https://github.com/larpalpatin/LarpCeption) | [ReVIctory](https://github.com/ReTerryDavis/ReVIctory) | Whiplash |

La recherche tient aussi compte d’AmericasLauncher, de Vodka, de Vodka Continued et de VIctory. Un build absent de la liste peut fonctionner via **PARCOURIR** s’il utilise une structure compatible.

## Vérification

Sous Windows, Save Transfer 1.6 a reconnu le nom d’un dossier SHADDER, trouvé une sauvegarde imbriquée et refusé de choisir automatiquement entre deux profils. Le transfert d’un fichier témoin vers un dossier Dagorhir a réussi.

Le script `check.ps1` vérifie également la détection de LMB dans un chemin profond et le blocage des transferts vers une installation sans sauvegarde. Ces tests utilisent des dossiers fictifs. Le chargement des sauvegardes en jeu sur les 45 builds reste à vérifier.

Pour reproduire le test depuis la racine du projet après compilation, lance `powershell -NoProfile -File .\test.ps1 .\Source\bin\Release\net48\SaveTransfer.exe`. Le script crée ses propres dossiers de test.

## Crédits

Merci à **La Minute Café**, créateur de **Save Transfer 1.4**, la version sur laquelle repose cette mise à jour.

[TikTok @laminutecafe1](https://www.tiktok.com/@laminutecafe1) · [Twitch](https://www.twitch.tv/laminutecafe) · [Discord NAKAMA](https://discord.gg/nakamas) · [Tous ses liens](https://linktr.ee/laminutecafe)

[Crédits et compilation](Source/COMPILER.md) · [Licence de la police Anton](Source/Assets/Fonts/Anton-OFL.txt).
