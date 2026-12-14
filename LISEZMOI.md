# Bureautique App

Mini appli Windows (C#, .NET 8) : interface WPF (flou acrylique Windows 11, coins arrondis, animations) + widgets WinForms.

- **Accueil** : monitoring (CPU, GPU, température GPU, VRAM, RAM) + lecteur de musique (Deezer…) avec pochette.
- **Widgets** : GIF / images posés sur le bureau (glisser pour déplacer, clic droit pour la taille, l'opacité, la position, le verrouillage).
- **Affichage** : résolution + fréquence (Hz) de chaque écran, retour automatique au bout de 15 s si tu ne confirmes pas.
- **Crosshair** : viseur par-dessus l'écran, 3 presets par jeu (Valorant, CS2, ROB RUN), éditeur (taille, couleur, forme…), presets perso, raccourci Ctrl+Maj+X, masquage auto dans Valorant (désactivable).
- **Aim trainer** : 3 modes (Gridshot, Réflexe, Tracking), durée et difficulté réglables, décompte, 10 derniers scores.
- **Veille** : éteindre / redémarrer / mettre en veille dans X temps (max 8 h), grand compte à rebours sur un autre écran.
- **Bonus** : fidget cube 3D anti-stress (6 faces : boutons, interrupteurs, joystick, engrenages, molette, bille + curseur), rotation 360° avec élan, sons générés par l'appli.
- **Paramètres** : couleur d'accent, transparence, effet de fond (acrylique / mica / uni) ; raccourcis clavier globaux pour la résolution, les Hz, les préréglages de couleurs, le crosshair, les widgets, et un raccourci pour valider un changement d'affichage sans quitter le jeu.
- **Couleurs** : préréglages (Normal, Valorant, CS2, Autres jeux, GTA 6) + saturation AMD, luminosité, contraste, gamma, rouge / vert / bleu.

## Lancer
- **Pour tester** : ouvre `BureautiqueApp.sln` dans Visual Studio, puis **F5**.
- **Au quotidien** : double-clic sur `Creer-exe.bat`, lance `App\BureautiqueApp.exe`, puis active « Lancer au démarrage » depuis cet exe.

Fermer la fenêtre la cache seulement : l'appli reste près de l'horloge (clic gauche = ouvrir, clic droit = menu).

## Couleurs refusées ?
- Gamma : double-clic sur `activer-gamma-etendu.reg` → Oui → redémarre le PC.
- Saturation : dans AMD Adrenalin → Affichage, active « Couleur personnalisée ».
- Désactive l'Éclairage nocturne et le HDR de Windows : ils écrasent les couleurs.

Réglages sauvegardés dans `%AppData%\BureautiqueApp\config.json`.

## IA locale (LM Studio + Claude Code)

Menu **IA → IA locale**.
- **Profils** : un profil = un modèle LM Studio + un contexte + un délai. « Modifier » pour les régler.
- **Lancer Claude Code** : charge le bon modèle avec le bon contexte (outil `lms` de LM Studio), puis ouvre Claude Code dans le terminal intégré, dans le dossier choisi.
- **PowerShell** : un terminal avec les réglages du profil (tape `claude`).
- **Fenêtre séparée** : même chose dans une fenêtre Windows à part.
- Terminal : Ctrl+C copie (s'il y a une sélection), Ctrl+V ou clic droit colle, Maj+Entrée = nouvelle ligne, Ctrl+molette = taille du texte.
- Les sessions continuent si tu fermes la fenêtre (BlopbLauncher reste près de l'horloge). Elles s'arrêtent quand tu quittes BlopbLauncher.
- Le terminal utilise WebView2 (déjà dans Windows 11) et xterm.js (licence MIT, dossier `Assets/Terminal`).

- **Optimiser la VRAM** : mesure la VRAM avec le modèle chargé et calcule le chiffre à mettre dans LM Studio (« Number of layers for which to force MoE weights onto CPU »), en gardant la marge choisie (ex. 2,5 Go pour YouTube).
- **Test de vitesse** : lecture (tokens/s avalés) et écriture (tokens/s produits), historique des 10 derniers tests.

## Rendus ISART

Menu **ÉCOLE → Rendus ISART** : tes deadlines avec le temps restant (vert / orange < 7 j / rouge < 48 h), « Chercher dans mes cours… » pour trouver les dates dans tes consignes (.docx, .pptx, .xlsx, .md, .txt), et un widget « Prochains rendus » pour le bureau.

## Catégories

**Paramètres → Catégories du menu** : décoche une catégorie pour la retirer du menu (elle ne charge plus rien).

## Live Nature

Menu **DÉTENTE → Live Nature** : webcams des pistes d'Ancelle, Serre Chevalier, Avoriaz, Isola 2000 et Valberg (lecteurs officiels Skaping / Webcam-HD). « Navigateur » ouvre la caméra dans ton navigateur, « Page officielle » toutes les webcams de la station. Le lecteur est détruit dès que tu quittes la page ; tu peux aussi désactiver la catégorie dans Paramètres.

## Donner le launcher à quelqu'un / nouveau PC

Double-clique **Creer-exe.bat** : il crée le dossier `App` (exe autonome, .NET inclus) et **BlopbLauncher-portable.zip**.
Sur l'autre PC : dézipper, lancer `BureautiqueApp.exe`. Au tout premier lancement, un assistant en 3 écrans propose le thème, l'écran et les widgets (relançable dans Paramètres → Catégories).
- La carte graphique est détectée toute seule : saturation via le pilote **AMD** ou **NVIDIA** (vibrance), capteurs AMD (ADL) ou NVIDIA (NVML). Gamma / contraste / RVB marchent partout.
- Onglet **IA locale** : l'encadré « Dépendances requises » montre ce qui manque (LM Studio, Claude Code, WebView2, modèle…) avec « Installer… ». Les profils sont créés automatiquement à partir des modèles trouvés sur ce PC.

## Modes

Menu **MODE** (en haut) : choisis ce que le launcher garde.
- **Performance** : Crosshair, Overlay FPS, Aim trainer, Affichage, Couleurs, Monitoring, Wi-Fi. Pas de thème, pas de fond, pas de flou, widgets coupés.
- **Équilibré** : Performance + Accueil, Widgets, Thèmes, Veille.
- **Ultra** : tout.
Rien n'est effacé : thème, fond et widgets reviennent en repassant en Équilibré ou Ultra.

## Mises à jour

À chaque **push sur main**, GitHub construit l'exe tout seul et le publie en *release* (`.github/workflows/release.yml`, onglet **Actions** du dépôt, 3 à 5 min).
Sous le nom du launcher : ● **Launcher à jour** (vert) ou ● **Mise à jour disponible** (orange).
- **Exe** (`App\BureautiqueApp.exe` ou zip) : « Installer la mise à jour » télécharge la release, remplace les fichiers et relance l'appli.
- **Visual Studio (F5)** : la version de développement ne s'installe pas toute seule, fais un **Pull** dans GitHub Desktop puis F5.
- La vérification se fait aussi 5 s après le lancement. Le dépôt doit être **public** (sinon « Vérification impossible »).

## Fichiers
| Fichier | Rôle |
|---|---|
| `Program.cs` | Point d'entrée, une seule copie à la fois |
| `AppController.cs` | Le « cerveau » : config, widgets, icône près de l'horloge |
| `MainWindow.xaml` / `.cs` | Fenêtre principale (Widgets, Affichage, Couleurs) |
| `ConfirmWindow.xaml` / `.cs` | « Garder ce mode d'affichage ? » avec compte à rebours |
| `Theme.xaml` | Tout le style : couleurs, boutons, curseurs, animations |
| `WindowEffects.cs` | Flou acrylique + coins arrondis Windows 11 |
| `GifWidget.cs` | Un widget façon Apple (coins arrondis lisses, ombre, liseré) ou sans cadre |
| `GifFrames.cs` | Lit les images d'un GIF et leur durée |
| `DarkMenu.cs` | Menus clic droit en thème sombre |
| `Crosshair.cs` | Modèle du crosshair + les 9 presets (sources dans les commentaires) |
| `CrosshairView.cs` | Dessine un crosshair (overlay et aperçus) |
| `CrosshairOverlay.cs` | Fenêtre transparente au centre de l'écran + raccourci clavier |
| `Hotkeys.cs` | Raccourcis clavier (modèle, textes, enregistrement auprès de Windows) |
| `ThemeManager.cs` | Couleur d'accent et transparence en direct |
| `ToastWindow.cs` | Petites notifications en bas de l'écran |
| `FidgetCube.cs` | Le cube 3D, sa rotation, son élan, son flottement |
| `FidgetFaces.cs` | Les pièces 3D interactives des 6 faces |
| `FidgetLayout.cs` | Où sont les pièces, leurs formes et couleurs |
| `FidgetMeshes.cs` | Fabrique les formes 3D (cube arrondi, cylindres, sphère, engrenages…) |
| `FidgetSounds.cs` | Les sons, fabriqués par calcul |
| `HardwareInfo.cs` | Noms des composants (WMI + registre) |
| `HardwareDrawings.cs` / `HardwareArt.cs` | Illustrations des composants |
| `SystemMonitor.cs` | Mesures du PC (compteurs Windows par cœur, capteurs AMD, mémoire, zones thermiques) |
| `HardwareRow.cs` | Une ligne de l'accueil par composant (anneaux + « Plus de détails ») |
| `FpsMonitor.cs` | Lecture des FPS / 1 % low via le journal DirectX de Windows (sans injection) |
| `FpsOverlay.cs` | Le panneau d'overlay visible en jeu |
| `MainWindow.Overlay.cs` | Page « Overlay FPS » |
| `MainWindow.Background.cs` | Fond personnalisé de l'appli (image / GIF) |
| `AimFullscreenWindow.cs` | Aim trainer en plein écran |
| `AudioManager.cs` / `MainWindow.Sound.cs` | Son : sortie audio, volume général et par appli |
| `PowerSaver.cs` | Mode économie quand la fenêtre est fermée |
| `ThemeCatalog.cs` | Liste des thèmes (Noël, Halloween, saisons, montagnes) + thème selon la date |
| `ThemeArt.cs` | Dessins des thèmes : accessoires sur le nom, décors de montagne |
| `ParticleLayer.cs` | Neige, feuilles, pétales, chauves-souris, lucioles… |
| `GarlandLayer.cs` | Guirlandes, toiles d'araignée, fanions, stalactites |
| `SnowCapAdorner.cs` | Neige posée sur les titres et les cartes |
| `MainWindow.Themes.cs` | Page « Thèmes » |
| `WifiService.cs` | Wi-Fi : signal, canal, réseaux voisins, appareils du réseau, nettoyage (sur ce PC uniquement) |
| `PingMonitor.cs` | Ping, gigue et paquets perdus (onglet Wi-Fi + overlay) |
| `NetUsageMonitor.cs` | Applis / adresses qui consomment le plus sur ce PC |
| `SpeedTest.cs` | Test de débit (serveurs Cloudflare) |
| `LiveChart.cs` / `ChannelChart.cs` | Graphique en direct et graphique des canaux Wi-Fi |
| `MainWindow.Wifi.cs` | Onglet « Wi-Fi & réseau » |
| `HwInfoReader.cs` | Températures du Ryzen lues chez HWiNFO (s'il est lancé) |
| `UiFrameRate.cs` / `MainWindow.Fluidity.cs` | Fluidité jusqu'à 240 images/s quand la fenêtre est active |
| `MainWindow.Bonus.cs` | Page Bonus à onglets (cube, spinner, dessin, slime) |
| `SpinnerModel.cs` / `HandSpinnerView.cs` | Hand spinner en 3D : 4 pièces × 10 réglages, physique, roulements réalistes |
| `DrawingBoard.cs` | Tableau de dessin (outils, formes, couleurs, annuler, export PNG) |
| `ColorPicker.cs` | Sélecteur de couleur complet (réutilisé partout) |
| `InteractiveWidgets.cs` | Widgets Musique (+ volume), Fidget cube, Hand spinner 3D, Dessin |
| `WeatherService.cs` / `WeatherChart.cs` / `MainWindow.Weather.cs` | Météo de la ville choisie sur 7 jours, heure par heure |
| `AppModes.cs` / `MainWindow.Modes.cs` | Modes Performance / Équilibré / Ultra |
| `ThemeArt.Universe.cs` / `StitchAdorner.cs` | Thèmes Atelier, ISART, Terminal, Néon Arena, Horizon Rétro |
| `UpdateChecker.cs` / `UpdateInstaller.cs` / `MainWindow.Update.cs` | Vérification et installation des mises à jour depuis GitHub |
| `MediaService.cs` | Musique en cours via les contrôles multimédias de Windows |
| `RingGauge.cs` | Jauges en anneau de l'accueil |
| `WidgetContent.cs` | Widgets horloge, météo, post-it, compte à rebours |
| `AimArena.cs` | Le jeu de l'aim trainer |
| `SleepCountdownWindow.cs` | Grand compte à rebours plein écran |
| `DisplayManager.cs` | Lit / change résolution et Hz |
| `ColorManager.cs` | Luminosité, contraste, gamma, RVB (rampe gamma) |
| `AmdColor.cs` | Saturation via le pilote AMD |
| `ColorPresets.cs` | Les préréglages et d'où viennent leurs valeurs |
| `AppConfig.cs` | Sauvegarde JSON |
| `Native.cs` | Fonctions Windows appelées depuis le C# |

`MainForm.cs` et `ConfirmDialog.cs` sont des restes de la version 1 : tu peux les supprimer.
