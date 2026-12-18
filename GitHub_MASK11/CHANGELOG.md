# Changelog — MASK 11 (by Sirch)

## v1.0 — Release Finale (18 décembre 2026)

### Boot & Installateur
- Boot direct BIOS + UEFI (`efisys_noprompt.bin`) sans invite clavier.
- Bypass matériel complet (TPM, SecureBoot, RAM, CPU, stockage).
- Thème installateur noir obsidienne + logo officiel **MASK 11** (bouclier + orbite) injecté dans toutes les ressources PE/MUI.
- Suppression de l'édition LTSC N sans codecs (Index 2) → installation directe de MASK 11 LTSC.
- OOBE conservant le choix de la langue/région, du clavier et du compte local (sans mise à jour bloquante ni compte Microsoft).

### Système, Vie privée & Performance
- Retrait complet du Microsoft Store, Edge, OneDrive, GameBar/Xbox, Copilot, Recall et bloatwares AppX / fonctionnalités héritées.
- Blocage de 28 services télémétrie/bloat, 36 tâches planifiées Windows 11 24H2 (`MareBackup`, `Microsoft Compatibility Appraiser Exp`, `Flighting\*`, `FamilySafety*`, `WinSAT`, etc.), 22 domaines `hosts` et règles pare-feu sur `StartMenuExperienceHost` / `SearchHost`.
- Windows Defender verrouillé en mode **100 % local** (zéro envoi de fichiers) + **SmartScreen** maintenu actif (`Warn`).
- Windows Update officiel conservé en **mode manuel** (zéro redémarrage forcé).
- Réglages Gaming/Création/Laptop auto-adaptatifs (ACPI Battery, MMCSS Games + Pro Audio, souris brute, HAGS, thème sombre, clic droit classique, ancien Bloc-notes).

### Suite native pré-installée hors-ligne (94 associations automatiques)
- **Brave v1.101.66** (durci par GPO, installé dans `Program Files` sans `BraveUpdate`) : `http`, `https`, `.htm`, `.html`, `.pdf`.
- **qView 7.1** (DLL Microsoft VC++ x64 embarquées, vérif MAJ désactivée) : 20 formats photo/image.
- **VLC 3.0.24 FR** (cache plugins pré-généré, zéro popup confidentialité/MAJ) : 45 formats audio & vidéo.
- **7-Zip 26.06 FR** (menu clic droit complet + Nouveau ZIP/7Z) : 20 formats d'archives.
- **Ancien Bloc-notes Win32** : `.txt`.

### Outils compagnons
- **`MASK Framework.exe`** (`341 Ko`, zéro UI, 0 Mo RAM au repos) : vérifie et restaure automatiquement télémétries, signatures *MASK 11 by Sirch*, DLL branding (`basebrd`/`shellbrd`/`winver` re-patchées en direct) et images OS après chaque démarrage et chaque mise à jour Windows (`Event ID 19`).
- **`MASK NetAnalyzer.exe`** (`354,5 Ko`) : auditeur réseau live + comparateur MASK 11 vs Windows 11 classique.
- Compression solide finale **`install.esd` (LZMS)** : ISO finale de **4,03 Go**.
