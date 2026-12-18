<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://github.com/SirchKohai/MASK-11/raw/main/GitHub_MASK11/assets/MASK11_logo_dark.png">
  <source media="(prefers-color-scheme: light)" srcset="https://github.com/SirchKohai/MASK-11/raw/main/GitHub_MASK11/assets/MASK11_logo_light.png">
  <img alt="MASK 11 by Sirch" src="https://github.com/SirchKohai/MASK-11/raw/main/GitHub_MASK11/assets/MASK11_logo_light.png" width="540">
</picture>

### Un Windows 11 24H2 LTSC ultra-léger, privé, rapide et **jamais cassé** — conçu et signé par **Sirch**.

[![Base OS](https://img.shields.io/badge/Base-Windows%2011%2024H2%20IoT%20LTSC%20(26100)-0f172a?style=for-the-badge&logo=windows11&logoColor=white)](#)
[![Langue](https://img.shields.io/badge/Langue-Fran%C3%A7ais%20(fr--FR)-1e293b?style=for-the-badge)](#)
[![Taille ISO](https://img.shields.io/badge/ISO-4.03%20Go%20(LZMS)-2563eb?style=for-the-badge)](#)
[![Télémétrie](https://img.shields.io/badge/T%C3%A9l%C3%A9m%C3%A9trie-0%20%25-16a34a?style=for-the-badge)](#)
[![Licence](https://img.shields.io/badge/Licence-MIT-64748b?style=for-the-badge)](LICENSE)

<br>

[![Soutenir sur PayPal](https://img.shields.io/badge/Soutenir%20le%20projet-PayPal-00457C?style=for-the-badge&logo=paypal&logoColor=white)](https://paypal.me/SirchKssosCORP)

</div>

---

## Introduction — Pourquoi MASK 11 ?

**MASK 11** est une déclinaison personnalisée et durcie de **Windows 11 24H2 IoT Enterprise LTSC (x64, `fr-FR`)**, pensée pour offrir le **meilleur équilibre** entre **sérénité, vie privée, réactivité et compatibilité totale**.

Conçu pour être le meilleur allié des :
- **PC Gamers** — latence réduite, priorité jeu/audio MMCSS, zéro GameBar/Xbox bloat, compatibilité anti-cheats 100 % préservée.
- **Petits PC Portables / Milieu de gamme** — faible consommation RAM & CPU, gestion d'alimentation auto-adaptative (batterie sur PC portable / hautes performances sur PC fixe).
- **Étudiants & Créateurs de contenu** — 100 % fonctionnel dès la première seconde hors-ligne : audio/micro, webcam, Wi-Fi/Bluetooth, impression/PDF, Capture d'écran, Calculatrice, Paint, suite média & bureautique légère déjà prête.

> **Philosophie MASK 11 :** un système **privé** qui ne téléphone pas à Microsoft à chaque clic, mais **jamais cassé** (`WinSxS`, `WinRE`, Windows Update officiel en manuel, Windows Defender local + SmartScreen et tous les pilotes critiques restent intacts).

---

## Aperçu rapide (mesures réelles en VM)

| Indicateur | Windows 11 classique | **MASK 11 (by Sirch)** |
|---|---|---|
| **Taille ISO (BIOS + UEFI)** | ~5,4 Go – 6,5 Go | **4,03 Go** (`install.esd` LZMS solide `3,27 Go`) |
| **RAM utilisée au repos** | ~3,8 Go – 4,5 Go | **~2,49 Go** |
| **Processus actifs** | ~180 – 220 | **~129** |
| **Connexions télémétrie / pub** | Dizaines en continu | **0** *(vérifié via MASK NetAnalyzer)* |
| **Compte Microsoft obligatoire** | Oui | **Non** *(compte local 100 % hors-ligne)* |
| **TPM / SecureBoot / RAM / CPU** | Bloqués sur PC anciens | **Bypass natif complet** |
| **Mises à jour Windows** | Forcées + reboots | **Windows Update officiel en manuel** *(protégé par MASK Framework)* |

---

## Détail complet de toutes les modifications

### 1. Boot, Installateur & Identité visuelle (100 % « MASK 11 by Sirch »)
- **Boot direct BIOS + UEFI** (`efisys_noprompt.bin`) sans invite *« Appuyez sur une touche... »*.
- **Bypass matériel complet** (`BypassTPMCheck`, `BypassSecureBootCheck`, `BypassRAMCheck`, `BypassCPUCheck`, `BypassStorageCheck`, `BypassDiskCheck`, `AllowUpgradesWithUnsupportedTPMOrCPU`).
- **Suppression de l'édition N sans codecs** (Index 2 supprimé) → saut automatique du sélecteur d'édition.
- **Thème installateur noir obsidienne** avec le logo officiel **MASK 11 (bouclier + orbite)** dans toutes les ressources PE (`spwizimg.dll`, `MediaSetupUIMgr.dll`, `ARUNIMG.dll`, `w32uiimg.dll`, `setup.exe`, `SetupPrep.exe`, `winpe.jpg`, `winre.jpg`).
- **Rebranding complet de l'OS** : toutes les chaînes MUI (`w32uires`, `spwizres`, `MediaSetupUIMgr`, `basebrd.dll.mui`, `winver.exe.mui`), bannières `basebrd.dll` (`winver`) et `shellbrd.dll` (12 ressources clair/sombre), BCD (`MASK 11 by Sirch`), logo OEM, 8 avatars par défaut et clé registre d'authenticité `HKLM\SOFTWARE\Sirch\MASK11`.
- **OOBE rapide & respectueux** : pas de vérification de mise à jour bloquante à l'OOBE, pas de compte Microsoft, pas d'écrans pub/télémétrie, tout en conservant le **choix du pays/région, du clavier et du nom d'utilisateur local**.

### 2. Vie privée & Suppression totale du bloatware
- **Zéro Microsoft Store, zéro Edge, zéro OneDrive, zéro GameBar/Xbox, zéro Copilot/Recall** : supprimés proprement hors-ligne et bloqués contre toute réinstallation silencieuse (`DoNotUpdateToEdgeWithChromium=1`, `DisableFileSyncNGSC=1`, `AllowGameDVR=0`, `TurnOffWindowsCopilot=1`, `AllowRecallEnablement=0`).
- **Zéro télémétrie Microsoft** :
  - Politiques registre verrouillées (`AllowTelemetry=0`, `CloudContent`, `AdvertisingInfo`, `WER`, `AppCompat`, `ActivityFeed`, `Location`, `WebSearch`/`BingSearch` OFF).
  - **28 services inutiles désactivés** (`DiagTrack`, `dmwappushservice`, `WerSvc`, `DPS`, `PcaSvc`, `Xbl*`, `BcastDVRUserService`, `SysMain`, `Fax`, `MapsBroker`, `RetailDemo`, etc.) — **aucun service critique touché**.
  - **36 tâches planifiées Windows 11 24H2 désactivées** (dont `MareBackup`, `Microsoft Compatibility Appraiser Exp`, `Flighting\FeatureConfig\*`, `OneSettings\RefreshCache`, `DeviceCensus`, `FamilySafety*`, `Diagnosis\*`, `WinSAT`, `QueueReporting`).
  - **Bouclier `hosts` chirurgical** : 22 domaines de télémétrie/pub bloqués (`0.0.0.0`) tout en préservant **Windows Update** et **SmartScreen**.
  - **Pare-feu anti-pings locaux** : bloque les requêtes cloud sortantes de `StartMenuExperienceHost.exe`, `SearchHost.exe`, `CompatTelRunner.exe` et `DeviceCensus.exe`.
  - **NTP neutre** : `pool.ntp.org` au lieu de `time.windows.com`.
- **Sécurité préservée (100 % locale)** :
  - **Windows Defender actif en mode 100 % local** : protection temps réel active, CPU plafonné à 25 %, **aucun envoi de fichiers ni télémétrie cloud MAPS** (`SpynetReporting=0`, `SubmitSamplesConsent=2`).
  - **SmartScreen maintenu actif** (`Warn`) pour prévenir contre les exécutables téléchargés suspects sans envoyer vos fichiers personnels.

### 3. Ergonomie, Gaming & Performance (Auto-Adaptatif)
- **Thème sombre intégral** + fond d'écran unique MASK 11 + **Menu clic droit classique** Windows 10 restauré nativement.
- **Ancien Bloc-notes Win32** (`C:\Windows\System32\notepad.exe`) verrouillé pour les fichiers `.txt`.
- **Explorateur optimisé** : extensions de fichiers visibles, ouverture directe sur *Ce PC*, zéro pub OneDrive, zéro icônes Widgets/Chat/Vue des tâches, menus ultra-réactifs (`MenuShowDelay=20`, fermeture rapide `2s`).
- **Gaming & Création** : `Mode Jeu` actif, souris brute sans accélération (`MouseSpeed=0`), `Win32PrioritySeparation=0x26`, `HAGS=ON`, MMCSS optimisé pour **Games** et **Pro Audio** (OBS, Premiere, DaVinci), touches rémanentes désactivées (plus de popup après 5× Shift en jeu), optimisations SSD NTFS (`disablelastaccess`, `disable8dot3`).
- **Auto-détection PC Portable vs PC Fixe** via ACPI Battery :
  - *PC Portable* → mode **Équilibré** + gestion batterie respectée.
  - *PC Fixe* → mode **Performances élevées** + `PowerThrottlingOff=1` + suspension sélective USB désactivée (stabilité souris/micro 1000 Hz).

### 4. Suite logicielle native pré-installée hors-ligne (94 associations automatiques)
Toutes les applications sont **pré-installées hors-ligne dans `Program Files`** (zéro installeur exécuté au démarrage, zéro bloatware d'auto-update dans `AppData`) et associées nativement avant l'OOBE via DISM (`OEMDefaultAssociations.xml`) :

| Catégorie | Logiciel intégré | Formats associés automatiquement |
|---|---|---|
| **Web & PDF** | **Brave v1.101.66** *(durci par GPO : zéro Crypto, Wallet, VPN, AI, News, P3A, Stats, BackgroundMode)* | `http`, `https`, `.htm`, `.html`, `.shtml`, `.xht`, `.xhtml`, `.pdf` *(8)* |
| **Photos / Images** | **qView 7.1** *(ultra-léger, mode sombre, DLL VC++ x64 embarquées, vérif MAJ OFF)* | `.jpg`, `.jpeg`, `.png`, `.webp`, `.gif`, `.bmp`, `.ico`, `.tif`, `.tiff`, `.avif`, `.heic`, `.heif`, `.svg`, `.jxl`, `.dds`, `.tga`, `.psd`, etc. *(20)* |
| **Audio & Vidéo** | **VLC 3.0.24 (FR)** *(cache plugins pré-généré, zéro popup confidentialité/MAJ)* | `.mp4`, `.mkv`, `.avi`, `.mov`, `.webm`, `.wmv`, `.flv`, `.ts`, `.mp3`, `.wav`, `.flac`, `.ogg`, `.opus`, `.aac`, `.m4a`, `.m3u8`, etc. *(45)* |
| **Archives** | **7-Zip 26.06 (FR)** *(menu clic droit complet + Nouveau → Archive ZIP / 7Z)* | `.7z`, `.rar`, `.zip`, `.tar`, `.gz`, `.tgz`, `.bz2`, `.xz`, `.zst`, `.cab`, `.001`, `.deb`, `.rpm`, etc. *(20)* |
| **Texte** | **Bloc-notes Classique Win32** | `.txt` *(1)* |

### 5. `MASK Framework` (moteur silencieux anti-casse après Windows Update)
Intégré dans `C:\Windows\System32\Mask11\Mask Framework\MASK Framework.exe` (`341 Ko`, **zéro interface, zéro raccourci, 0 Mo RAM au repos**).

Vous installez vos mises à jour directement via le **Windows Update officiel** (en mode manuel). À chaque démarrage (`Boot +25s`, `Logon +10s`) **et automatiquement 10 s après chaque installation Windows Update (`Event ID 19`)**, la tâche `MASK11_Framework_Shield` (SID universel `S-1-5-18`) exécute `MASK Framework` en moins d'une seconde pour :
1. **Maintenir toute la télémétrie désactivée** (politiques, 28 services, 36 tâches 24H2, `hosts`, pare-feu, blocage Edge/GameBar).
2. **Vérifier et restaurer les signatures « MASK 11 by Sirch »** (registre, OEM, `bcdedit`).
3. **Re-patcher en direct les DLL branding** (`basebrd.dll`, `basebrd.dll.mui`, `shellbrd.dll`, `winver.exe.mui`) si Windows Update les remplace — **sans jamais downgrader les DLL Microsoft** — et restaurer les images/avatars/wallpaper depuis le coffre `\Windows\Branding\MASK11\backup\` en cas de modification.

### 6. `MASK NetAnalyzer` (outil d'audit réseau compagnon)
Application autonome `.NET 4.8` incluse en source dans `tools/MASK_NetAnalyzer/` permettant de capturer en temps réel les connexions DNS/TCP/UDP d'un PC, d'exporter des rapports JSON/HTML et de comparer côte à côte **MASK 11 vs Windows 11 classique**.

---

## Structure du dépôt

```text
├── assets/                          # Logos officiels MASK 11 (clair, sombre, bouclier)
├── config/                          # autounattend.xml, OEMDefaultAssociations.xml, mask11.theme
├── scripts/                         # Scripts PowerShell de build ISO, patch PE & configuration OS
├── tools/
│   ├── MASK_Framework/              # Code source C# du moteur silencieux anti-télémétrie & branding
│   └── MASK_NetAnalyzer/            # Code source C# de l'analyseur réseau comparatif
├── CHANGELOG.md                     # Historique détaillé des versions
├── SIGNATURE_PROUVE_AUTEUR_SIRCH.txt# Empreintes SHA-256 officielles d'antériorité
└── LICENSE                          # Licence MIT
```

> **Note légale :** ce dépôt ne contient **aucun fichier binaire ou ISO Microsoft Windows**. Pour construire votre propre ISO MASK 11, utilisez votre propre image officielle **Windows 11 24H2 IoT Enterprise LTSC (x64, `fr-FR`)** avec les scripts du dossier `scripts/` (`wimlib-imagex`, `7-Zip` et Windows ADK `oscdimg`).

---

## Authenticité & Empreinte SHA-256 (Build v1.0)

```text
Auteur       : Sirch
Build        : 2026-12-18 (Windows 11 24H2 IoT LTSC — 26100)
Taille ISO   : 4,03 Go (4 327 813 120 octets)
SHA-256 ISO  : 81BC9C6D9D4F90CECE3377F7205A73B671A16683F92E471837EAB3FA78FF840C
SHA-256 Logo : D0BD20884A61CA0C7253681DE4A7B77C6CCC007196ABD4E7820324F031483F6E
```

---

## Soutenir le projet

**MASK 11** est un projet indépendant, gratuit et sans aucune publicité ni télémétrie. Si MASK 11 redonne vie à ton PC ou te fait gagner du temps, tu peux soutenir le développement (et m'offrir un café) via PayPal :

<div align="center">

[![Faire un don via PayPal](https://img.shields.io/badge/Faire%20un%20don%20via-PayPal-00457C?style=for-the-badge&logo=paypal&logoColor=white)](https://paypal.me/SirchKssosCORP)

</div>

---

<div align="center">
  <sub>Conçu et signé par <strong>Sirch</strong> — Projet <strong>MASK 11</strong> (2026)</sub>
</div>
