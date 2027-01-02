using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Mando
{
    // ==================== SYSTEM TRAY APPLICATION CONTEXT ====================
    class MonitorAppContext : ApplicationContext
    {
        public static MonitorAppContext ActiveInstance { get; private set; }

        private NotifyIcon TrayIcon;
        private StatusForm StatusWin;
        private Icon AppIcon;
        private ContextMenuStrip TrayMenu;
        private DarkMenuRenderer MenuRenderer;
        private ToolStripMenuItem StatusHeaderItem;
        private ToolStripMenuItem StartupMenuItem;
        private ToolStripMenuItem DemoMenuItem;
        private ToolStripMenuItem ThemeMenuItem;
        private ToolStripMenuItem ThemeSlateItem;
        private ToolStripMenuItem ThemeMossItem;
        private ToolStripMenuItem ThemeStealthItem;
        private HotkeyWindow Hotkeys;
        private Font openItemFont;
        private readonly SynchronizationContext UiSyncCtx;
        private bool Exiting = false;

        private static string FormatStatusHeaderText()
        {
            return "Mando Desktop \u00B7 Solo USB :" + Program.Port + (DemoSimulator.Enabled ? " (Demo)" : "");
        }

        public MonitorAppContext(bool startMinimized)
        {
            ActiveInstance = this;
            AppIcon = Program.CreateAppIcon();
            StatusWin = new StatusForm(AppIcon, this);
            UiSyncCtx = SynchronizationContext.Current;
            try { DisplayBrightnessManager.InitializeOnUiThread(); } catch { }
            try { Hotkeys = new HotkeyWindow(); } catch { }

            UiPalette p = UiPalette.FromTheme(Program.CurrentTheme);
            DarkColorTable ct = new DarkColorTable(p);
            MenuRenderer = new DarkMenuRenderer(ct, p);

            TrayMenu = new ContextMenuStrip();
            TrayMenu.Renderer = MenuRenderer;
            TrayMenu.BackColor = p.Card;
            TrayMenu.ForeColor = p.Text;
            TrayMenu.Opening += delegate
            {
                if (StatusHeaderItem != null) StatusHeaderItem.Text = FormatStatusHeaderText();
                SyncDemoMenu();
                SyncStartupMenu();
            };

            StatusHeaderItem = new ToolStripMenuItem(FormatStatusHeaderText());
            StatusHeaderItem.Enabled = false;
            TrayMenu.Items.Add(StatusHeaderItem);
            TrayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem openItem = new ToolStripMenuItem("Abrir Mando Desktop");
            openItemFont = new Font(openItem.Font, FontStyle.Bold);
            openItem.Font = openItemFont;
            openItem.Click += delegate { ShowMainWindow(); };
            TrayMenu.Items.Add(openItem);

            ToolStripMenuItem copyItem = new ToolStripMenuItem("Copiar URL USB");
            copyItem.Click += delegate
            {
                string primary = "http://127.0.0.1:" + Program.Port;
                try
                {
                    Clipboard.SetText(primary);
                    if (TrayIcon != null)
                    {
                        TrayIcon.ShowBalloonTip(1500, "Mando Desktop", "URL USB copiada: " + primary, ToolTipIcon.Info);
                    }
                }
                catch { }
            };
            TrayMenu.Items.Add(copyItem);

            DemoMenuItem = new ToolStripMenuItem("Modo Demo");
            DemoMenuItem.CheckOnClick = true;
            DemoMenuItem.Checked = DemoSimulator.Enabled;
            DemoMenuItem.Click += delegate
            {
                bool on = DemoMenuItem.Checked;
                DemoSimulator.SetEnabled(on);
                AppConfig.DemoMode = on;
                AppConfig.Save(Program.BaseDir);
                if (StatusWin != null && !StatusWin.IsDisposed) StatusWin.SyncDemoUi();
            };
            TrayMenu.Items.Add(DemoMenuItem);

            StartupMenuItem = new ToolStripMenuItem("Iniciar con Windows");
            StartupMenuItem.CheckOnClick = true;
            StartupMenuItem.Checked = Program.IsStartupEnabled();
            StartupMenuItem.Click += delegate
            {
                Program.SetStartupEnabled(StartupMenuItem.Checked);
                if (StatusWin != null && !StatusWin.IsDisposed) StatusWin.SyncStartupCheckbox();
            };
            TrayMenu.Items.Add(StartupMenuItem);

            ThemeMenuItem = new ToolStripMenuItem("Tema");
            ThemeSlateItem = new ToolStripMenuItem("Matte Slate (Técnico)");
            ThemeSlateItem.Click += delegate { if (StatusWin != null && !StatusWin.IsDisposed) StatusWin.SelectAppTheme("slate"); };
            ThemeMossItem = new ToolStripMenuItem("Moss Carbon (Verde)");
            ThemeMossItem.Click += delegate { if (StatusWin != null && !StatusWin.IsDisposed) StatusWin.SelectAppTheme("moss"); };
            ThemeStealthItem = new ToolStripMenuItem("Midnight Stealth (Noche)");
            ThemeStealthItem.Click += delegate { if (StatusWin != null && !StatusWin.IsDisposed) StatusWin.SelectAppTheme("stealth"); };
            ThemeMenuItem.DropDownItems.Add(ThemeSlateItem);
            ThemeMenuItem.DropDownItems.Add(ThemeMossItem);
            ThemeMenuItem.DropDownItems.Add(ThemeStealthItem);
            TrayMenu.Items.Add(ThemeMenuItem);
            SyncMenuTheme(Program.CurrentTheme);

            TrayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Cerrar Mando Desktop");
            exitItem.Click += delegate { ExitApp(); };
            TrayMenu.Items.Add(exitItem);

            TrayIcon = new NotifyIcon();
            TrayIcon.Icon = AppIcon;
            TrayIcon.Text = "Mando Desktop - Solo USB (127.0.0.1:" + Program.Port + ")";
            TrayIcon.ContextMenuStrip = TrayMenu;
            TrayIcon.Visible = true;
            TrayIcon.DoubleClick += delegate { ShowMainWindow(); };

            if (!startMinimized)
            {
                ShowMainWindow();
            }
        }

        public void SyncStartupMenu()
        {
            if (StartupMenuItem != null)
            {
                StartupMenuItem.Checked = Program.IsStartupEnabled();
            }
        }

        public void SyncDemoMenu()
        {
            if (DemoMenuItem != null)
            {
                DemoMenuItem.Checked = DemoSimulator.Enabled;
            }
        }

        public void SyncMenuTheme(string themeId)
        {
            string id = Program.NormalizeThemeId(themeId);
            if (ThemeSlateItem != null) ThemeSlateItem.Checked = (id == "slate");
            if (ThemeMossItem != null) ThemeMossItem.Checked = (id == "moss");
            if (ThemeStealthItem != null) ThemeStealthItem.Checked = (id == "stealth");
            if (MenuRenderer == null || TrayMenu == null) return;
            UiPalette p = UiPalette.FromTheme(id);
            MenuRenderer.SetPalette(p);
            TrayMenu.BackColor = p.Card;
            TrayMenu.ForeColor = p.Text;
            if (ThemeMenuItem != null && ThemeMenuItem.DropDown != null)
            {
                ThemeMenuItem.DropDown.BackColor = p.Card;
                ThemeMenuItem.DropDown.ForeColor = p.Text;
                ThemeMenuItem.DropDown.Invalidate();
            }
            TrayMenu.Invalidate();
        }

        public void ShowMainWindow()
        {
            if (StatusWin == null || StatusWin.IsDisposed) return;
            StatusWin.SyncDemoUi();
            if (!StatusWin.Visible)
            {
                StatusWin.Show();
            }
            if (StatusWin.WindowState == FormWindowState.Minimized)
            {
                StatusWin.WindowState = FormWindowState.Normal;
            }
            StatusWin.Activate();
            StatusWin.RefreshInfo();
        }

        public void ExitApp()
        {
            if (StatusWin != null && !StatusWin.IsDisposed && StatusWin.IsHandleCreated && StatusWin.InvokeRequired)
            {
                try
                {
                    StatusWin.BeginInvoke(new MethodInvoker(ExitApp));
                    return;
                }
                catch { }
            }
            else if (UiSyncCtx != null && SynchronizationContext.Current != UiSyncCtx)
            {
                try
                {
                    UiSyncCtx.Post(delegate { ExitApp(); }, null);
                    return;
                }
                catch { }
            }
            if (Exiting) return;
            Exiting = true;
            if (ActiveInstance == this) ActiveInstance = null;
            Program.AllowExit = true;
            if (StatusWin != null && !StatusWin.IsDisposed)
            {
                try { StatusWin.StopTimersForShutdown(); } catch { }
            }
            if (TrayIcon != null)
            {
                try { TrayIcon.Visible = false; } catch { }
                try { TrayIcon.Dispose(); } catch { }
                TrayIcon = null;
            }
            Program.ShutdownAll();
            try { DisplayBrightnessManager.Shutdown(); } catch { }
            if (StatusWin != null)
            {
                try { if (!StatusWin.IsDisposed && StatusWin.IsHandleCreated) StatusWin.Close(); } catch { }
                try { if (!StatusWin.IsDisposed) StatusWin.Dispose(); } catch { }
                StatusWin = null;
            }
            try { if (Hotkeys != null) { Hotkeys.Dispose(); Hotkeys = null; } } catch { }
            if (openItemFont != null)
            {
                try { openItemFont.Dispose(); } catch { }
                openItemFont = null;
            }
            if (TrayMenu != null)
            {
                try { TrayMenu.Dispose(); } catch { }
                TrayMenu = null;
            }
            if (AppIcon != null)
            {
                try { AppIcon.Dispose(); } catch { }
                AppIcon = null;
            }
            ExitThread();
        }

        public void SyncVoiceHotkey()
        {
            try
            {
                if (Hotkeys != null) Hotkeys.SyncVoiceHotkey(AppConfig.VoiceHotkeyEnabled);
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (ActiveInstance == this) ActiveInstance = null;
                if (TrayIcon != null)
                {
                    try { TrayIcon.Visible = false; } catch { }
                    try { TrayIcon.Dispose(); } catch { }
                    TrayIcon = null;
                }
                if (TrayMenu != null)
                {
                    try { TrayMenu.Dispose(); } catch { }
                    TrayMenu = null;
                }
                if (openItemFont != null)
                {
                    try { openItemFont.Dispose(); } catch { }
                    openItemFont = null;
                }
                if (Hotkeys != null)
                {
                    try { Hotkeys.Dispose(); } catch { }
                    Hotkeys = null;
                }
                try { DisplayBrightnessManager.Shutdown(); } catch { }
                if (StatusWin != null)
                {
                    try { if (!StatusWin.IsDisposed) StatusWin.Dispose(); } catch { }
                    StatusWin = null;
                }
                if (AppIcon != null)
                {
                    try { AppIcon.Dispose(); } catch { }
                    AppIcon = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
