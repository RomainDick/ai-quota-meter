using AIQuotaMeter.Core;

namespace AIQuotaMeter;

internal sealed class SettingsForm : Form
{
    private const int ContentWidth = 380;
    private const int ThresholdStep = 5;
    private const int ThresholdGap = 5;

    private readonly UsageStore store;
    private readonly FlowLayoutPanel content;
    private readonly RadioButton gauges = Radio("Jauges");
    private readonly RadioButton text = Radio("Texte");
    private readonly NumericUpDown warn = Numeric(30, 95);
    private readonly NumericUpDown critical = Numeric(35, 100);
    private readonly CheckBox notifications = Check("Notifications aux seuils et au reset");
    private readonly CheckBox launchAtLogin = Check("Lancer au démarrage");
    private readonly CheckBox claudeVisible = Check("Claude");
    private readonly CheckBox codexVisible = Check("Codex");
    private readonly CheckBox accountQuota = Check("Lire le quota via le compte Claude");
    private readonly Label claudeStatus = Caption("");
    private readonly Button claudeAction = Action("Se connecter…");
    private readonly Button claudeCancel = Action("Annuler");
    private readonly Label claudeError = Caption("");
    private readonly CheckBox automaticUpdates = Check("Rechercher automatiquement chaque jour");
    private readonly Label updateStatus = Caption("");
    private readonly Button updateAction = Action("Rechercher");
    private bool updating;

    public SettingsForm(UsageStore store)
    {
        this.store = store;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "AI Quota Meter — Réglages";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = true;
        Icon = Icon.ExtractAssociatedIcon(AppServices.Executable);
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        content = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
        };
        Controls.Add(content);

        Section("Affichage");
        Row(Label("Barre des tâches"), gauges, text);
        Row(Label("Seuil orange"), warn, Label("%"));
        Row(Label("Seuil rouge"), critical, Label("%"));
        Add(notifications);
        Add(launchAtLogin);

        Section("Outils affichés");
        Row(claudeVisible, codexVisible);
        Add(Caption("Un outil sans fenêtre 5 h en cours est masqué automatiquement."));

        Section("Claude");
        Add(accountQuota);
        Row(claudeStatus, claudeAction, claudeCancel);
        Add(Caption("Le jeton est chiffré pour ta session Windows (DPAPI) et envoyé uniquement à Anthropic."));
        claudeError.ForeColor = Theme.Red;
        Add(claudeError);

        Section("Mises à jour");
        Add(automaticUpdates);
        Row(updateStatus, updateAction);

        var uninstall = new LinkLabel
        {
            Text = "Désinstaller AI Quota Meter…",
            AutoSize = true,
            LinkColor = Theme.Red,
            ActiveLinkColor = Theme.Red,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(0, 18, 0, 0),
        };
        uninstall.LinkClicked += (_, _) => store.Uninstall();
        var done = Action("Terminé");
        done.Click += (_, _) => Close();
        AcceptButton = done;
        CancelButton = done;
        var footer = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Width = ContentWidth, Margin = new Padding(0, 12, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(uninstall, 0, 0);
        footer.Controls.Add(done, 1, 0);
        uninstall.Anchor = AnchorStyles.Left;
        done.Anchor = AnchorStyles.Right;
        content.Controls.Add(footer);

        Wire();
        ResumeLayout(true);
        Sync();
        store.Changed += Sync;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        store.Changed -= Sync;
        base.OnFormClosed(e);
    }

    private void Wire()
    {
        gauges.CheckedChanged += (_, _) => Apply();
        text.CheckedChanged += (_, _) => Apply();
        warn.ValueChanged += (_, _) => Apply();
        critical.ValueChanged += (_, _) => Apply();
        notifications.CheckedChanged += (_, _) => Apply();
        claudeVisible.CheckedChanged += (_, _) => Apply();
        codexVisible.CheckedChanged += (_, _) => Apply();
        launchAtLogin.CheckedChanged += (_, _) =>
        {
            if (!updating) store.LaunchAtLogin = launchAtLogin.Checked;
        };
        accountQuota.CheckedChanged += (_, _) =>
        {
            if (!updating) store.AccountQuota = accountQuota.Checked;
        };
        automaticUpdates.CheckedChanged += (_, _) =>
        {
            if (!updating) store.AutomaticUpdateCheck = automaticUpdates.Checked;
        };
        claudeAction.Click += (_, _) =>
        {
            if (store.ClaudeLoggedIn)
            {
                store.LogoutFromClaude();
            }
            else
            {
                store.LoginToClaude();
            }
        };
        claudeCancel.Click += (_, _) => store.CancelClaudeLogin();
        updateAction.Click += (_, _) =>
        {
            if (store.Update is not null)
            {
                store.InstallUpdate();
            }
            else
            {
                store.CheckForUpdates(true);
            }
        };
    }

    private void Apply()
    {
        if (updating) return;
        critical.Minimum = warn.Value + ThresholdGap;
        var settings = store.Settings with
        {
            DisplayMode = text.Checked ? DisplayMode.Text : DisplayMode.Gauges,
            WarnThreshold = (double)warn.Value,
            CriticalThreshold = (double)critical.Value,
            Notifications = notifications.Checked,
        };
        store.ApplySettings(settings.WithProvider("claude", claudeVisible.Checked).WithProvider("codex", codexVisible.Checked));
    }

    private void Sync()
    {
        updating = true;
        SuspendLayout();
        var settings = store.Settings;
        gauges.Checked = settings.DisplayMode == DisplayMode.Gauges;
        text.Checked = settings.DisplayMode == DisplayMode.Text;
        warn.Value = Math.Clamp((decimal)settings.Warn, warn.Minimum, warn.Maximum);
        critical.Minimum = warn.Value + ThresholdGap;
        critical.Value = Math.Clamp((decimal)settings.Critical, critical.Minimum, critical.Maximum);
        notifications.Checked = settings.Notifications;
        launchAtLogin.Checked = store.LaunchAtLogin;
        claudeVisible.Checked = !settings.IsHidden("claude");
        codexVisible.Checked = !settings.IsHidden("codex");
        accountQuota.Checked = store.AccountQuota;

        claudeStatus.Text = store.ClaudeLoginInProgress
            ? "Valide la connexion dans ton navigateur…"
            : store.ClaudeLoggedIn ? "Connecté, renouvellement automatique" : "Non connecté";
        claudeAction.Text = store.ClaudeLoggedIn ? "Se déconnecter" : "Se connecter…";
        claudeAction.Visible = !store.ClaudeLoginInProgress;
        claudeCancel.Visible = store.ClaudeLoginInProgress;
        claudeError.Text = store.ClaudeLoginError ?? "";
        claudeError.Visible = store.ClaudeLoginError is not null;

        automaticUpdates.Checked = store.AutomaticUpdateCheck;
        var current = Updater.CurrentVersion;
        updateStatus.ForeColor = store.UpdateStatus == UpdateStatus.Failed ? Theme.Red : SystemColors.GrayText;
        updateStatus.Text = store.UpdateStatus switch
        {
            UpdateStatus.Checking => "Recherche en cours…",
            UpdateStatus.Installing => "Installation…",
            UpdateStatus.Failed => store.UpdateError ?? "Échec de la recherche",
            _ when store.Update is { } update => $"Version {update.Version} disponible",
            UpdateStatus.UpToDate => $"Version {current}, à jour",
            _ => $"Version {current}",
        };
        updateAction.Text = store.Update is null ? "Rechercher" : store.CanSelfUpdate ? "Mettre à jour" : "Télécharger";
        updateAction.Enabled = store.UpdateStatus is not (UpdateStatus.Checking or UpdateStatus.Installing);
        ResumeLayout(true);
        updating = false;
    }

    private void Section(string title)
    {
        var label = new Label
        {
            Text = title,
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, content.Controls.Count == 0 ? 0 : 16, 0, 6),
        };
        content.Controls.Add(label);
    }

    private void Add(Control control)
    {
        control.Margin = new Padding(0, 2, 0, 2);
        content.Controls.Add(control);
    }

    private void Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 2, 0, 2),
        };
        foreach (var control in controls)
        {
            control.Anchor = AnchorStyles.Left;
            control.Margin = new Padding(0, 3, 10, 3);
            row.Controls.Add(control);
        }
        content.Controls.Add(row);
    }

    private static Label Label(string value) => new() { Text = value, AutoSize = true, UseMnemonic = false };

    private static Label Caption(string value) => new()
    {
        Text = value,
        AutoSize = true,
        MaximumSize = new Size(ContentWidth, 0),
        ForeColor = SystemColors.GrayText,
        UseMnemonic = false,
    };

    private static RadioButton Radio(string value) => new() { Text = value, AutoSize = true, UseMnemonic = false };

    private static CheckBox Check(string value) => new() { Text = value, AutoSize = true, UseMnemonic = false };

    private static Button Action(string value) => new()
    {
        Text = value,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(88, 0),
        UseMnemonic = false,
    };

    private static NumericUpDown Numeric(int minimum, int maximum) => new()
    {
        Minimum = minimum,
        Maximum = maximum,
        Increment = ThresholdStep,
        Width = 60,
        TextAlign = HorizontalAlignment.Right,
    };
}
