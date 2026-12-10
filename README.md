# AI Quota Meter

Application de barre de menus macOS, et de zone de notification Windows, qui affiche la consommation de **Claude Code** et **Codex** :

- fenêtre de 5 h et quota hebdomadaire, en jauges colorées (vert / orange / rouge) ou en texte ;
- tokens consommés sur 5 h, aujourd'hui et sur 7 jours ;
- projection de l'heure à laquelle le quota sera atteint au rythme actuel ;
- historique du jour, notifications aux seuils et à la réinitialisation ;
- masquage automatique d'un outil sans fenêtre en cours.

Requiert macOS 13 ou plus récent, ou Windows 10 ou 11 (x64) : voir [Windows](#windows).

## Installation

1. Télécharge **AIQuotaMeter.dmg** depuis la [dernière release](https://github.com/RomainDick/ai-quota-meter/releases/latest), ouvre-le et glisse **AIQuotaMeter** sur **Applications**.
2. Ouvre l'app. La première fois, macOS la bloque car elle n'est pas notarisée par Apple :
   - **macOS 15 et plus** : Réglages Système › Confidentialité et sécurité, puis **Ouvrir quand même** en bas de la page ;
   - **macOS 13 et 14** : clic droit sur l'app › Ouvrir, puis **Ouvrir**.
3. Au premier lancement, l'app propose de se ranger dans Applications si elle n'y est pas. Ouvre ensuite le menu et clique sur **Se connecter à Claude** : la connexion se fait dans le navigateur, sans terminal, et suffit même avec l'app de bureau Claude seule. Le hook Claude Code proposé au lancement est facultatif.

Le hook se retire ou se réinstalle dans les réglages de l'app (roue crantée), qui proposent aussi **Désinstaller AI Quota Meter** : hook retiré, `statusLine` précédente restaurée, données supprimées et app mise à la corbeille.

### En une commande

Sans blocage macOS, car un fichier téléchargé avec `curl` n'est pas mis en quarantaine :

```sh
curl -fsSL https://raw.githubusercontent.com/RomainDick/ai-quota-meter/main/install.sh | sh
```

Désinstallation équivalente :

```sh
curl -fsSL https://raw.githubusercontent.com/RomainDick/ai-quota-meter/main/uninstall.sh | sh
```

## Mises à jour

Une fois par jour, l'app consulte la dernière release GitHub. Si une version plus récente existe, le menu affiche **Version X disponible** et une notification part, une seule fois par version. **Mettre à jour** télécharge l'archive, vérifie sa somme de contrôle, remplace l'app sur place et la relance : aucun blocage macOS, car le téléchargement n'est pas mis en quarantaine.

La recherche automatique se désactive dans les réglages, qui permettent aussi de la lancer à la main. En ligne de commande : `~/Applications/AIQuotaMeter.app/Contents/MacOS/AIQuotaMeter --update`.

Venant d'**AI Usage Bar** (ancien nom, 0.3.0 et avant) : installe la nouvelle version, l'ancienne app est mise à la corbeille au premier lancement et le hook Claude Code est repointé automatiquement. Les réglages et l'historique sont conservés.

## Fonctionnement

- **Claude, via le compte** : toutes les 5 minutes, l'app demande le quota à Anthropic ; il inclut Claude Code, l'app de bureau, Cowork et claude.ai. **Se connecter à Claude** (menu ou réglages) ouvre la page de connexion de Claude dans le navigateur, avec l'autorisation de Claude Code limitée à la lecture du profil. Le jeton obtenu est rangé dans le trousseau macOS (entrée `AI Quota Meter-claude`) et renouvelé automatiquement ; la connexion dure environ un mois, après quoi une notification invite à se reconnecter en un clic. Sans connexion, l'app lit en secours le jeton de Claude Code s'il est encore valide, sans jamais le modifier. Cette lecture se désactive dans les réglages. En ligne de commande : `AIQuotaMeter --claude-login`, `--claude-logout` et `--claude-quota` (diagnostic), depuis `~/Applications/AIQuotaMeter.app/Contents/MacOS/`.
- **Claude, via la `statusLine`** (facultatif) : l'installation remplace la `statusLine` par `AIQuotaMeter --statusline`, qui enregistre un relevé dans `~/Library/Application Support/ai-usage-bar/` puis affiche l'ancienne `statusLine` si tu en avais une (elle est conservée et chaînée, et `~/.claude/settings.json` est sauvegardé dans `settings.json.ai-usage-bar.bak`). Le relevé le plus récent des deux sources est affiché.
- **Codex** : le quota et les tokens sont lus dans `~/.codex/sessions`.
- Les tokens consommés ne quittent pas la machine. Le jeton Claude n'est envoyé qu'à Anthropic (`api.anthropic.com` et `platform.claude.com`), et la recherche de mise à jour contacte GitHub sans rien envoyer d'autre que la requête. L'adresse de quota d'Anthropic n'est pas documentée publiquement : si elle change, seule la `statusLine` reste utilisable.

## Windows

Installation en une commande dans PowerShell :

```powershell
irm https://raw.githubusercontent.com/RomainDick/ai-quota-meter/main/install.ps1 | iex
```

Le script vérifie la somme de contrôle, copie `AIQuotaMeter.exe` dans `%LOCALAPPDATA%\Programs\AIQuotaMeter`, ajoute **AI Quota Meter** au menu Démarrer et lance l'app, sans avertissement SmartScreen. En téléchargeant à la main **AIQuotaMeter-windows-x64.zip** depuis les releases, SmartScreen avertit car l'exe n'est pas signé : **Informations complémentaires › Exécuter quand même**.

- L'icône s'affiche dans la zone de notification. Sous Windows 11, elle est d'abord rangée dans le menu des icônes cachées (flèche ^) : fais-la glisser dans la barre des tâches pour la garder visible. Clic gauche pour ouvrir le détail, clic droit pour le menu.
- Le jeton Claude est chiffré pour ta session Windows (DPAPI) dans `%LOCALAPPDATA%\AIQuotaMeter`, avec les réglages et l'historique. Sans connexion, l'app lit en secours le jeton de Claude Code dans `%USERPROFILE%\.claude\.credentials.json`.
- Codex est lu dans `%USERPROFILE%\.codex\sessions`. Un Codex lancé dans WSL range ses sessions dans le système de fichiers Linux : l'app ne les voit pas.
- Pas de `statusLine` sous Windows : le quota Claude vient uniquement du compte.
- Le démarrage avec Windows, la recherche de mise à jour et la désinstallation sont dans les réglages. Une mise à jour remplace l'exe sur place et relance l'app.
- En ligne de commande : `AIQuotaMeter.exe --claude-login`, `--claude-logout`, `--claude-quota [--renew]` et `--update`. Dans PowerShell, ajoute `| Write-Output` pour que la console attende la fin de la commande, l'exe étant une application graphique.

Compiler depuis les sources requiert le SDK .NET 11 :

```powershell
cd windows
dotnet test
dotnet publish src/AIQuotaMeter -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

## Compiler depuis les sources

Requiert les outils de développement Apple (`xcode-select --install`).

```sh
git clone https://github.com/RomainDick/ai-quota-meter.git
cd ai-quota-meter
./install.sh
```

## Publier une version

```sh
./scripts/release.sh 0.4.0
```

Le script met à jour la version, crée le tag et le pousse. GitHub Actions construit alors un binaire universel (Apple Silicon et Intel) et publie `AIQuotaMeter.dmg` et `AIQuotaMeter.zip`, puis l'exe Windows `AIQuotaMeter-windows-x64.zip`, avec leurs sommes de contrôle, dans les releases.

## Limites

L'app est signée ad hoc et n'est pas notarisée par Apple : macOS demande une autorisation manuelle à la première ouverture d'une app téléchargée depuis le navigateur (voir Installation).
