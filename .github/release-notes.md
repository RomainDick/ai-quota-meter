## Installation

1. Télécharge **AIQuotaMeter.dmg**, ouvre-le et glisse **AIQuotaMeter** sur **Applications**.
2. Ouvre l'app. La première fois, macOS la bloque car elle n'est pas notarisée par Apple :
   - **macOS 15 et plus** : Réglages Système › Confidentialité et sécurité, puis **Ouvrir quand même** en bas de la page ;
   - **macOS 13 et 14** : clic droit sur l'app › Ouvrir, puis **Ouvrir**.
3. Ouvre le menu et clique sur **Se connecter à Claude** : la connexion se fait dans le navigateur, sans terminal, y compris si tu n'utilises que l'app de bureau. Le hook proposé au premier lancement est facultatif : il ajoute un relevé à chaque échange dans le terminal.

Installation en une commande, sans blocage macOS :

```sh
curl -fsSL https://raw.githubusercontent.com/RomainDick/ai-quota-meter/main/install.sh | sh
```

## Windows (10 et 11, x64)

Installation en une commande dans PowerShell, sans avertissement SmartScreen :

```powershell
irm https://raw.githubusercontent.com/RomainDick/ai-quota-meter/main/install.ps1 | iex
```

Ou télécharge **AIQuotaMeter-windows-x64.zip**, extrais **AIQuotaMeter.exe** et lance-le ; SmartScreen avertit car l'exe n'est pas signé : **Informations complémentaires › Exécuter quand même**.
