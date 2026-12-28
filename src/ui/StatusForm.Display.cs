using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace PCMonitor
{
    // ==================== TAB 6: BRILLO PC (AUTO-BRIGHTNESS OVERLAYS) ====================
    partial class StatusForm : Form
    {
        private class RoundedSlider : Control
        {
            private int _min = 0;
            private int _max = 100;
            private int _val = 50;
            private bool _dragging = false;
            private bool _hover = false;
            private UiPalette _pal;
            private bool _hasPal = false;

            public event EventHandler ValueChanged;

            public RoundedSlider()
            {
                this.SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.SupportsTransparentBackColor,
                    true
                );
                this.Height = 24;
                this.Cursor = Cursors.Hand;
                this.TabStop = true;
            }

            public int Minimum
            {
                get { return _min; }
                set
                {
                    _min = value;
                    if (_max < _min) _max = _min;
                    if (_val < _min) _val = _min;
                    Invalidate();
                }
            }

            public int Maximum
            {
                get { return _max; }
                set
                {
                    _max = value;
                    if (_min > _max) _min = _max;
                    if (_val > _max) _val = _max;
                    Invalidate();
                }
            }

            public int Value
            {
                get { return _val; }
                set
                {
                    int clamped = Math.Max(_min, Math.Min(_max, value));
                    if (_val != clamped)
                    {
                        _val = clamped;
                        Invalidate();
                        EventHandler h = ValueChanged;
                        if (h != null) h(this, EventArgs.Empty);
                    }
                }
            }

            public void SetValueSilent(int value)
            {
                int clamped = Math.Max(_min, Math.Min(_max, value));
                if (_val != clamped)
                {
                    _val = clamped;
                    Invalidate();
                }
            }

            public void ApplyPalette(UiPalette pal)
            {
                _pal = pal;
                _hasPal = true;
                if (this.Parent != null) this.BackColor = this.Parent.BackColor;
                Invalidate();
            }

            private void SetFromMouseX(int x)
            {
                int pad = 9;
                int usable = Math.Max(1, this.Width - pad * 2);
                double frac = (double)(x - pad) / (double)usable;
                if (frac < 0.0) frac = 0.0;
                if (frac > 1.0) frac = 1.0;
                int next = _min + (int)Math.Round(frac * (_max - _min));
                this.Value = next;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left && this.Enabled)
                {
                    this.Focus();
                    _dragging = true;
                    SetFromMouseX(e.X);
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_dragging && this.Enabled)
                {
                    SetFromMouseX(e.X);
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (_dragging)
                {
                    _dragging = false;
                    Invalidate();
                }
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (!this.Capture && _dragging)
                {
                    _dragging = false;
                    Invalidate();
                }
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hover = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hover = false;
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                if (!this.Enabled) return;
                int step = Math.Max(1, (_max - _min) / 25);
                this.Value = _val + (e.Delta > 0 ? step : -step);
            }

            protected override bool IsInputKey(Keys keyData)
            {
                if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down) return true;
                return base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (!this.Enabled) return;
                if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { this.Value = _val - 1; e.Handled = true; }
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { this.Value = _val + 1; e.Handled = true; }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                UiPalette p = _hasPal ? _pal : UiPalette.FromTheme(Program.CurrentTheme);
                Graphics g = e.Graphics;
                SmoothingMode prev = g.SmoothingMode;
                try
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    int pad = 9;
                    int trackH = 6;
                    int cy = this.Height / 2;
                    int trackW = Math.Max(8, this.Width - pad * 2);
                    Rectangle trackRect = new Rectangle(pad, cy - trackH / 2, trackW, trackH);

                    using (GraphicsPath trackPath = ThemeHelper.CreateRoundedRect(trackRect, 3))
                    using (SolidBrush trackBr = new SolidBrush(p.Input))
                    using (Pen trackPen = new Pen(p.BorderControl, 1f))
                    {
                        g.FillPath(trackBr, trackPath);
                        g.DrawPath(trackPen, trackPath);
                    }

                    double frac = (_max > _min) ? ((double)(_val - _min) / (double)(_max - _min)) : 0.0;
                    if (frac < 0.0) frac = 0.0;
                    if (frac > 1.0) frac = 1.0;
                    int fillW = (int)Math.Round(frac * trackW);
                    Color activeCol = this.Enabled ? p.Accent : p.BorderStrong;
                    if (fillW > 2)
                    {
                        Rectangle fillRect = new Rectangle(pad, cy - trackH / 2, fillW, trackH);
                        using (GraphicsPath fillPath = ThemeHelper.CreateRoundedRect(fillRect, 3))
                        using (SolidBrush fillBr = new SolidBrush(activeCol))
                        {
                            g.FillPath(fillBr, fillPath);
                        }
                    }

                    int thumbX = pad + fillW;
                    int thumbR = (_dragging || _hover) ? 8 : 7;
                    if (_dragging || this.Focused)
                    {
                        using (SolidBrush halo = new SolidBrush(Color.FromArgb(65, p.Accent)))
                        {
                            g.FillEllipse(halo, thumbX - thumbR - 3, cy - thumbR - 3, (thumbR + 3) * 2, (thumbR + 3) * 2);
                        }
                    }
                    using (SolidBrush thumbBr = new SolidBrush(this.Enabled ? p.Text : p.TextDisabled))
                    using (Pen thumbPen = new Pen(activeCol, 2f))
                    {
                        g.FillEllipse(thumbBr, thumbX - thumbR, cy - thumbR, thumbR * 2, thumbR * 2);
                        g.DrawEllipse(thumbPen, thumbX - thumbR, cy - thumbR, thumbR * 2, thumbR * 2);
                    }
                }
                finally
                {
                    g.SmoothingMode = prev;
                }
            }
        }

        private class RoundedDimBar : Control
        {
            private double _currentPct = 0.0;
            private double _targetPct = 0.0;
            private UiPalette _pal;
            private bool _hasPal = false;

            public RoundedDimBar()
            {
                this.SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true
                );
                this.Height = 8;
            }

            public void SetValues(double currentPct, double targetPct)
            {
                double nextCur = Math.Max(0.0, Math.Min(100.0, currentPct));
                double nextTgt = Math.Max(0.0, Math.Min(100.0, targetPct));
                if (Math.Abs(_currentPct - nextCur) < 0.05 && Math.Abs(_targetPct - nextTgt) < 0.05)
                {
                    return;
                }
                _currentPct = nextCur;
                _targetPct = nextTgt;
                Invalidate();
            }

            public void ApplyPalette(UiPalette pal)
            {
                _pal = pal;
                _hasPal = true;
                if (this.Parent != null) this.BackColor = this.Parent.BackColor;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                UiPalette p = _hasPal ? _pal : UiPalette.FromTheme(Program.CurrentTheme);
                Graphics g = e.Graphics;
                SmoothingMode prev = g.SmoothingMode;
                try
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Rectangle r = new Rectangle(0, 0, Math.Max(4, this.Width - 1), Math.Max(4, this.Height - 1));
                    using (GraphicsPath bgPath = ThemeHelper.CreateRoundedRect(r, r.Height / 2))
                    using (SolidBrush bgBr = new SolidBrush(p.Input))
                    {
                        g.FillPath(bgBr, bgPath);
                    }

                    double curFrac = Math.Max(0.0, Math.Min(1.0, _currentPct / 75.0));
                    int fw = (int)Math.Round(curFrac * r.Width);
                    if (fw > 2)
                    {
                        Rectangle fr = new Rectangle(0, 0, fw, r.Height);
                        using (GraphicsPath fp = ThemeHelper.CreateRoundedRect(fr, r.Height / 2))
                        using (SolidBrush fBr = new SolidBrush(p.Accent))
                        {
                            g.FillPath(fBr, fp);
                        }
                    }

                    double tgtFrac = Math.Max(0.0, Math.Min(1.0, _targetPct / 75.0));
                    int tx = (int)Math.Round(tgtFrac * r.Width);
                    if (Math.Abs(_targetPct - _currentPct) >= 0.5 && tx >= 1 && tx < r.Width)
                    {
                        using (Pen marker = new Pen(p.Warn, 2f))
                        {
                            g.DrawLine(marker, tx, 0, tx, r.Height);
                        }
                    }
                }
                finally
                {
                    g.SmoothingMode = prev;
                }
            }
        }

        private class DisplayScreenCardRefs
        {
            public string Key;
            public bool Primary;
            public CardPanel Card;
            public Panel AccentBar;
            public Label NameLbl;
            public Label DeviceLbl;
            public CardPanel PrimaryBadge;
            public Label PrimaryBadgeLbl;
            public CardPanel GameBadge;
            public Label GameBadgeLbl;
            public FlatToggle EnabledToggle;
            public Label LiveDimLbl;
            public RoundedDimBar DimBar;
            public Label CurveLbl;
            public RoundedSlider CurveSlider;
            public Label MaxDimLbl;
            public RoundedSlider MaxDimSlider;
        }

        private Panel DisplayRootTab;
        private Panel DisplayColumn;
        private Label DisplayPageTitleLbl;
        private Label DisplayPageSubLbl;
        private Panel DisplayPageDivider;

        private CardPanel DisplayGeneralCard;
        private Label DisplayGeneralHeadingLbl;
        private FlatToggle DisplayGlobalToggle;
        private FlatToggle DisplayIgnoreGamesToggle;
        private Label DisplayIgnoreGamesDescLbl;
        private Label DisplaySpeedLbl;
        private FlatButton DisplaySpeedSlowBtn;
        private FlatButton DisplaySpeedMediumBtn;
        private FlatButton DisplaySpeedFastBtn;
        private Label DisplaySpeedHintLbl;
        private string CurrentDisplayTransitionSpeed = "fast";
        private Panel DisplayGenDiv;
        private CardPanel DisplayLuxBox;
        private Panel DisplayLuxDot;
        private Color DisplayLuxDotColor;
        private Label DisplayLuxReadoutLbl;
        private Label DisplayLuxAgeLbl;
        private CardPanel DisplayGameOverrideBadge;
        private Label DisplayGameOverrideLbl;
        private FlatButton DisplayRefreshScreensBtn;

        private CardPanel DisplayScreensCard;
        private Label DisplayScreensHeadingLbl;
        private Label DisplayScreensSubLbl;
        private Label DisplayNoScreensLbl;
        private List<DisplayScreenCardRefs> DisplayScreenCards = new List<DisplayScreenCardRefs>();
        private Panel DisplayBottomSpacer;

        private System.Windows.Forms.Timer DisplaySaveTimer;
        private System.Windows.Forms.Timer DisplayLiveTimer;
        private bool SuppressDisplayEvents = false;
        private string LastScreenLayoutSignature = "";

        private void StopDisplayTimersForShutdown()
        {
            if (DisplayLiveTimer != null)
            {
                try { DisplayLiveTimer.Stop(); } catch { }
            }
            if (DisplaySaveTimer != null)
            {
                bool pending = DisplaySaveTimer.Enabled;
                try { DisplaySaveTimer.Stop(); } catch { }
                if (pending)
                {
                    try { AppConfig.Save(Program.BaseDir); } catch { }
                }
            }
        }

        private void DisposeDisplayTimers()
        {
            StopDisplayTimersForShutdown();
            if (DisplayLiveTimer != null)
            {
                try { DisplayLiveTimer.Dispose(); } catch { }
                DisplayLiveTimer = null;
            }
            if (DisplaySaveTimer != null)
            {
                try { DisplaySaveTimer.Dispose(); } catch { }
                DisplaySaveTimer = null;
            }
        }

        private void ScheduleDisplayConfigSave()
        {
            if (DisplaySaveTimer == null)
            {
                DisplaySaveTimer = new System.Windows.Forms.Timer();
                DisplaySaveTimer.Interval = 250;
                DisplaySaveTimer.Tick += delegate
                {
                    if (DisplaySaveTimer != null) DisplaySaveTimer.Stop();
                    AppConfig.Save(Program.BaseDir);
                };
            }
            DisplaySaveTimer.Stop();
            DisplaySaveTimer.Start();
        }

        private void SyncDisplayLiveTimerState()
        {
            if (DisplayLiveTimer == null) return;
            bool shouldRun = (this.Visible && ActiveTopTab == 6 && !this.IsDisposed && !this.Disposing);
            if (shouldRun && !DisplayLiveTimer.Enabled)
            {
                DisplayLiveTimer.Start();
            }
            else if (!shouldRun && DisplayLiveTimer.Enabled)
            {
                DisplayLiveTimer.Stop();
            }
        }

        private void BuildDisplayTab(Panel panel)
        {
            DisplayRootTab = panel;
            DisplayRootTab.AutoScroll = true;
            DisplayRootTab.BackColor = Palette.Bg;
            DisplayRootTab.Padding = new Padding(0);
            DisplayLuxDotColor = Palette.Muted;

            DisplayColumn = new Panel();
            DisplayColumn.Location = new Point(0, 0);
            DisplayColumn.Size = new Size(840, 820);
            DisplayColumn.BackColor = Palette.Bg;
            DisplayRootTab.Controls.Add(DisplayColumn);

            DisplayPageTitleLbl = new Label();
            DisplayPageTitleLbl.Text = "Brillo PC";
            DisplayPageTitleLbl.Font = DisplayFont;
            DisplayPageTitleLbl.ForeColor = Palette.Text;
            DisplayPageTitleLbl.BackColor = Palette.Bg;
            DisplayPageTitleLbl.Location = new Point(28, 18);
            DisplayPageTitleLbl.AutoSize = true;
            DisplayColumn.Controls.Add(DisplayPageTitleLbl);

            DisplayPageSubLbl = new Label();
            DisplayPageSubLbl.Text = "Atenuación automática por pantalla usando el sensor de luz del Xiaomi Mi A1 (capas click-through).";
            DisplayPageSubLbl.Font = BodyFont;
            DisplayPageSubLbl.ForeColor = Palette.Muted;
            DisplayPageSubLbl.BackColor = Palette.Bg;
            DisplayPageSubLbl.AutoSize = false;
            DisplayColumn.Controls.Add(DisplayPageSubLbl);

            DisplayPageDivider = new Panel();
            DisplayPageDivider.Height = 1;
            DisplayPageDivider.BackColor = Palette.Border;
            DisplayColumn.Controls.Add(DisplayPageDivider);

            // Card 1: Configuración general
            DisplayGeneralCard = new CardPanel();
            DisplayGeneralCard.CornerRadius = Palette.CardRadius;
            DisplayGeneralCard.BorderThickness = 1;
            DisplayGeneralCard.BackColor = Palette.Card;
            DisplayGeneralCard.FillColor = Palette.Card;
            DisplayGeneralCard.BorderColor = Palette.Border;
            DisplayColumn.Controls.Add(DisplayGeneralCard);

            DisplayGeneralHeadingLbl = new Label();
            DisplayGeneralHeadingLbl.Text = "Control automático";
            DisplayGeneralHeadingLbl.Font = TitleFont;
            DisplayGeneralHeadingLbl.ForeColor = Palette.Text;
            DisplayGeneralHeadingLbl.BackColor = Palette.Card;
            DisplayGeneralHeadingLbl.AutoSize = true;
            DisplayGeneralCard.Controls.Add(DisplayGeneralHeadingLbl);

            DisplayRefreshScreensBtn = new FlatButton();
            DisplayRefreshScreensBtn.Text = "Actualizar pantallas";
            DisplayRefreshScreensBtn.Variant = "secondary";
            DisplayRefreshScreensBtn.Font = BodyFont;
            DisplayRefreshScreensBtn.ApplyPalette(Palette);
            DisplayRefreshScreensBtn.Click += delegate
            {
                DisplayBrightnessManager.ForceApplyNow(true);
                LoadDisplayUi();
            };
            DisplayGeneralCard.Controls.Add(DisplayRefreshScreensBtn);

            DisplayGlobalToggle = new FlatToggle();
            DisplayGlobalToggle.LabelText = "Activar brillo automático en PC";
            DisplayGlobalToggle.Font = BodyBoldFont;
            DisplayGlobalToggle.ApplyPalette(Palette);
            DisplayGlobalToggle.CheckedChanged += delegate
            {
                if (SuppressDisplayEvents) return;
                AppConfig.PcAutoBrightEnabled = DisplayGlobalToggle.Checked;
                AppConfig.Save(Program.BaseDir);
                DisplayBrightnessManager.ForceApplyNow(false);
                RefreshDisplayLiveStatus();
            };
            DisplayGeneralCard.Controls.Add(DisplayGlobalToggle);

            DisplayIgnoreGamesToggle = new FlatToggle();
            DisplayIgnoreGamesToggle.LabelText = "No atenuar pantalla principal al jugar (excepto SWGoH)";
            DisplayIgnoreGamesToggle.Font = BodyBoldFont;
            DisplayIgnoreGamesToggle.ApplyPalette(Palette);
            DisplayIgnoreGamesToggle.CheckedChanged += delegate
            {
                if (SuppressDisplayEvents) return;
                AppConfig.PcAutoBrightIgnoreGamesPrimary = DisplayIgnoreGamesToggle.Checked;
                AppConfig.Save(Program.BaseDir);
                DisplayBrightnessManager.ForceApplyNow(false);
                RefreshDisplayLiveStatus();
            };
            DisplayGeneralCard.Controls.Add(DisplayIgnoreGamesToggle);

            DisplayIgnoreGamesDescLbl = new Label();
            DisplayIgnoreGamesDescLbl.Text = "Cuando hay un juego activo (salvo Star Wars: Galaxy of Heroes), el monitor principal vuelve a 0% de atenuación. Usa capas negras click-through (DDC/VCP no compatible).";
            DisplayIgnoreGamesDescLbl.Font = MetaFont;
            DisplayIgnoreGamesDescLbl.ForeColor = Palette.Muted;
            DisplayIgnoreGamesDescLbl.BackColor = Palette.Card;
            DisplayIgnoreGamesDescLbl.AutoSize = false;
            DisplayGeneralCard.Controls.Add(DisplayIgnoreGamesDescLbl);

            DisplaySpeedLbl = new Label();
            DisplaySpeedLbl.Text = "Velocidad de transición";
            DisplaySpeedLbl.Font = BodyBoldFont;
            DisplaySpeedLbl.ForeColor = Palette.Text;
            DisplaySpeedLbl.BackColor = Palette.Card;
            DisplaySpeedLbl.AutoSize = false;
            DisplayGeneralCard.Controls.Add(DisplaySpeedLbl);

            DisplaySpeedSlowBtn = MakeDisplaySpeedButton("Lenta", "slow");
            DisplaySpeedMediumBtn = MakeDisplaySpeedButton("Media", "medium");
            DisplaySpeedFastBtn = MakeDisplaySpeedButton("Rápida", "fast");

            DisplaySpeedHintLbl = new Label();
            DisplaySpeedHintLbl.Text = "";
            DisplaySpeedHintLbl.Font = MetaFont;
            DisplaySpeedHintLbl.ForeColor = Palette.Muted;
            DisplaySpeedHintLbl.BackColor = Palette.Card;
            DisplaySpeedHintLbl.AutoSize = false;
            DisplayGeneralCard.Controls.Add(DisplaySpeedHintLbl);

            DisplayGenDiv = new Panel();
            DisplayGenDiv.Height = 1;
            DisplayGenDiv.BackColor = Palette.Border;
            DisplayGeneralCard.Controls.Add(DisplayGenDiv);

            DisplayLuxBox = new CardPanel();
            DisplayLuxBox.CornerRadius = Palette.ControlRadius;
            DisplayLuxBox.BorderThickness = 1;
            DisplayLuxBox.BackColor = Palette.Elevated;
            DisplayLuxBox.FillColor = Palette.Elevated;
            DisplayLuxBox.BorderColor = Palette.Border;
            DisplayGeneralCard.Controls.Add(DisplayLuxBox);

            DisplayLuxDot = new Panel();
            DisplayLuxDot.Size = new Size(9, 9);
            DisplayLuxDot.BackColor = Palette.Elevated;
            DisplayLuxDot.Paint += delegate(object sender, PaintEventArgs e)
            {
                PaintStatusDot(e.Graphics, DisplayLuxDot.ClientRectangle, DisplayLuxDotColor);
            };
            DisplayLuxBox.Controls.Add(DisplayLuxDot);

            DisplayLuxReadoutLbl = new Label();
            DisplayLuxReadoutLbl.Text = "Luz del celular: esperando lectura...";
            DisplayLuxReadoutLbl.Font = BodyBoldFont;
            DisplayLuxReadoutLbl.ForeColor = Palette.Text;
            DisplayLuxReadoutLbl.BackColor = Palette.Elevated;
            DisplayLuxReadoutLbl.AutoSize = false;
            DisplayLuxBox.Controls.Add(DisplayLuxReadoutLbl);

            DisplayLuxAgeLbl = new Label();
            DisplayLuxAgeLbl.Text = "Sin datos recientes del Xiaomi Mi A1";
            DisplayLuxAgeLbl.Font = MetaFont;
            DisplayLuxAgeLbl.ForeColor = Palette.Muted;
            DisplayLuxAgeLbl.BackColor = Palette.Elevated;
            DisplayLuxAgeLbl.AutoSize = false;
            DisplayLuxBox.Controls.Add(DisplayLuxAgeLbl);

            DisplayGameOverrideBadge = new CardPanel();
            DisplayGameOverrideBadge.CornerRadius = Palette.ControlRadius;
            DisplayGameOverrideBadge.BorderThickness = 1;
            DisplayGameOverrideBadge.BackColor = Palette.WarnBg;
            DisplayGameOverrideBadge.FillColor = Palette.WarnBg;
            DisplayGameOverrideBadge.BorderColor = Palette.Warn;
            DisplayGameOverrideBadge.Visible = false;
            DisplayLuxBox.Controls.Add(DisplayGameOverrideBadge);

            DisplayGameOverrideLbl = new Label();
            DisplayGameOverrideLbl.Text = "Juego activo · Principal en 0%";
            DisplayGameOverrideLbl.Font = MetaBoldFont;
            DisplayGameOverrideLbl.ForeColor = Palette.Warn;
            DisplayGameOverrideLbl.BackColor = Palette.WarnBg;
            DisplayGameOverrideLbl.TextAlign = ContentAlignment.MiddleCenter;
            DisplayGameOverrideLbl.AutoSize = false;
            DisplayGameOverrideBadge.Controls.Add(DisplayGameOverrideLbl);

            // Card 2: Pantallas detectadas
            DisplayScreensCard = new CardPanel();
            DisplayScreensCard.CornerRadius = Palette.CardRadius;
            DisplayScreensCard.BorderThickness = 1;
            DisplayScreensCard.BackColor = Palette.Card;
            DisplayScreensCard.FillColor = Palette.Card;
            DisplayScreensCard.BorderColor = Palette.Border;
            DisplayColumn.Controls.Add(DisplayScreensCard);

            DisplayScreensHeadingLbl = new Label();
            DisplayScreensHeadingLbl.Text = "Pantallas detectadas";
            DisplayScreensHeadingLbl.Font = TitleFont;
            DisplayScreensHeadingLbl.ForeColor = Palette.Text;
            DisplayScreensHeadingLbl.BackColor = Palette.Card;
            DisplayScreensHeadingLbl.AutoSize = true;
            DisplayScreensCard.Controls.Add(DisplayScreensHeadingLbl);

            DisplayScreensSubLbl = new Label();
            DisplayScreensSubLbl.Text = "Cada cambio en la curva o el máximo se aplica en vivo y se guarda automáticamente.";
            DisplayScreensSubLbl.Font = MetaFont;
            DisplayScreensSubLbl.ForeColor = Palette.Muted;
            DisplayScreensSubLbl.BackColor = Palette.Card;
            DisplayScreensSubLbl.AutoSize = false;
            DisplayScreensCard.Controls.Add(DisplayScreensSubLbl);

            DisplayNoScreensLbl = new Label();
            DisplayNoScreensLbl.Text = "No se detectaron pantallas activas.";
            DisplayNoScreensLbl.Font = BodyFont;
            DisplayNoScreensLbl.ForeColor = Palette.Muted;
            DisplayNoScreensLbl.BackColor = Palette.Card;
            DisplayNoScreensLbl.AutoSize = true;
            DisplayNoScreensLbl.Visible = false;
            DisplayScreensCard.Controls.Add(DisplayNoScreensLbl);

            DisplayBottomSpacer = new Panel();
            DisplayBottomSpacer.BackColor = Palette.Bg;
            DisplayColumn.Controls.Add(DisplayBottomSpacer);

            DisplayLiveTimer = new System.Windows.Forms.Timer();
            DisplayLiveTimer.Interval = 400;
            DisplayLiveTimer.Tick += delegate
            {
                if (!this.Visible || ActiveTopTab != 6)
                {
                    DisplayLiveTimer.Stop();
                    return;
                }
                RefreshDisplayLiveStatus();
            };

            DisplayRootTab.Resize += delegate { LayoutDisplayView(); };
            DisplayRootTab.VisibleChanged += delegate
            {
                if (DisplayRootTab.Visible && ActiveTopTab == 6) RefreshDisplayLiveStatus();
                SyncDisplayLiveTimerState();
            };
            LayoutDisplayView();
        }

        private string BuildScreenSignature(List<DisplayBrightnessManager.ScreenStatusSnapshot> screens)
        {
            if (screens == null || screens.Count == 0) return "";
            string[] parts = new string[screens.Count];
            for (int i = 0; i < screens.Count; i++)
            {
                DisplayBrightnessManager.ScreenStatusSnapshot s = screens[i];
                parts[i] = (s.Key ?? "") + "|" + (s.FriendlyName ?? "") + "|" + (s.Primary ? "1" : "0");
            }
            return string.Join(";", parts);
        }

        private void ClearDisplayScreenCards()
        {
            for (int i = 0; i < DisplayScreenCards.Count; i++)
            {
                DisplayScreenCardRefs r = DisplayScreenCards[i];
                if (r != null && r.Card != null)
                {
                    try { DisplayScreensCard.Controls.Remove(r.Card); } catch { }
                    try { r.Card.Dispose(); } catch { }
                }
            }
            DisplayScreenCards.Clear();
        }

        private void RebuildDisplayScreenCards(List<DisplayBrightnessManager.ScreenStatusSnapshot> screens)
        {
            ClearDisplayScreenCards();
            LastScreenLayoutSignature = BuildScreenSignature(screens);
            DisplayNoScreensLbl.Visible = (screens == null || screens.Count == 0);
            if (screens == null || screens.Count == 0) return;

            for (int i = 0; i < screens.Count; i++)
            {
                DisplayBrightnessManager.ScreenStatusSnapshot s = screens[i];
                DisplayScreenCardRefs r = new DisplayScreenCardRefs();
                r.Key = s.Key;
                r.Primary = s.Primary;

                CardPanel card = new CardPanel();
                card.CornerRadius = Palette.ControlRadius;
                card.BorderThickness = 1;
                card.BackColor = Palette.Elevated;
                card.FillColor = Palette.Elevated;
                card.BorderColor = Palette.Border;
                DisplayScreensCard.Controls.Add(card);
                r.Card = card;

                Panel accentBar = new Panel();
                accentBar.BackColor = s.Primary ? Palette.Accent : Palette.BorderStrong;
                card.Controls.Add(accentBar);
                r.AccentBar = accentBar;

                Label nameLbl = new Label();
                nameLbl.Text = string.IsNullOrEmpty(s.FriendlyName) ? s.DeviceName : s.FriendlyName;
                nameLbl.Font = BodyBoldFont;
                nameLbl.ForeColor = Palette.Text;
                nameLbl.BackColor = Palette.Elevated;
                nameLbl.AutoSize = true;
                card.Controls.Add(nameLbl);
                r.NameLbl = nameLbl;

                Label devLbl = new Label();
                devLbl.Text = string.Format(CultureInfo.InvariantCulture, "{0} · {1}×{2}", s.DeviceName, s.Bounds.Width, s.Bounds.Height);
                devLbl.Font = MetaFont;
                devLbl.ForeColor = Palette.Muted;
                devLbl.BackColor = Palette.Elevated;
                devLbl.AutoSize = false;
                card.Controls.Add(devLbl);
                r.DeviceLbl = devLbl;

                CardPanel primBadge = new CardPanel();
                primBadge.CornerRadius = Palette.ControlRadius;
                primBadge.BorderThickness = 1;
                primBadge.BackColor = Palette.AccentDim;
                primBadge.FillColor = Palette.AccentDim;
                primBadge.BorderColor = Palette.Accent;
                primBadge.Visible = s.Primary;
                card.Controls.Add(primBadge);
                r.PrimaryBadge = primBadge;

                Label primLbl = new Label();
                primLbl.Text = "Principal";
                primLbl.Font = MetaBoldFont;
                primLbl.ForeColor = Palette.Accent;
                primLbl.BackColor = Palette.AccentDim;
                primLbl.TextAlign = ContentAlignment.MiddleCenter;
                primLbl.AutoSize = false;
                primBadge.Controls.Add(primLbl);
                r.PrimaryBadgeLbl = primLbl;

                CardPanel gameBadge = new CardPanel();
                gameBadge.CornerRadius = Palette.ControlRadius;
                gameBadge.BorderThickness = 1;
                gameBadge.BackColor = Palette.WarnBg;
                gameBadge.FillColor = Palette.WarnBg;
                gameBadge.BorderColor = Palette.Warn;
                gameBadge.Visible = s.GameBlocked;
                card.Controls.Add(gameBadge);
                r.GameBadge = gameBadge;

                Label gameLbl = new Label();
                gameLbl.Text = "Pausado por juego";
                gameLbl.Font = MetaBoldFont;
                gameLbl.ForeColor = Palette.Warn;
                gameLbl.BackColor = Palette.WarnBg;
                gameLbl.TextAlign = ContentAlignment.MiddleCenter;
                gameLbl.AutoSize = false;
                gameBadge.Controls.Add(gameLbl);
                r.GameBadgeLbl = gameLbl;

                string screenKey = s.Key;
                string screenFriendly = s.FriendlyName;

                FlatToggle enToggle = new FlatToggle();
                enToggle.LabelText = "Activar";
                enToggle.Font = BodyFont;
                enToggle.ApplyPalette(Palette);
                enToggle.SetCheckedSilent(s.Enabled);
                enToggle.CheckedChanged += delegate
                {
                    if (SuppressDisplayEvents) return;
                    AppConfig.PcDisplayBrightConfig cfg = AppConfig.FindOrCreatePcDisplayConfig(screenKey, screenFriendly);
                    cfg.Enabled = enToggle.Checked;
                    AppConfig.UpsertPcDisplayConfig(cfg);
                    AppConfig.Save(Program.BaseDir);
                    DisplayBrightnessManager.ForceApplyNow(false);
                    RefreshDisplayLiveStatus();
                };
                card.Controls.Add(enToggle);
                r.EnabledToggle = enToggle;

                Label liveLbl = new Label();
                liveLbl.Text = "Atenuación actual: 0.0% · Objetivo: 0.0%";
                liveLbl.Font = MetaFont;
                liveLbl.ForeColor = Palette.TextSecondary;
                liveLbl.BackColor = Palette.Elevated;
                liveLbl.AutoSize = false;
                card.Controls.Add(liveLbl);
                r.LiveDimLbl = liveLbl;

                RoundedDimBar dimBar = new RoundedDimBar();
                dimBar.BackColor = Palette.Elevated;
                dimBar.ApplyPalette(Palette);
                dimBar.SetValues(s.CurrentDimPct, s.TargetDimPct);
                card.Controls.Add(dimBar);
                r.DimBar = dimBar;

                Label curveLbl = new Label();
                curveLbl.Text = string.Format(CultureInfo.InvariantCulture, "Sensibilidad de curva: {0:F2}×", s.CurveScale);
                curveLbl.Font = BodyFont;
                curveLbl.ForeColor = Palette.Text;
                curveLbl.BackColor = Palette.Elevated;
                curveLbl.AutoSize = false;
                card.Controls.Add(curveLbl);
                r.CurveLbl = curveLbl;

                RoundedSlider curveSlider = new RoundedSlider();
                curveSlider.Minimum = 25;
                curveSlider.Maximum = 150;
                curveSlider.SetValueSilent((int)Math.Round(AppConfig.PcDisplayBrightConfig.ClampCurveScale(s.CurveScale) * 100.0));
                curveSlider.BackColor = Palette.Elevated;
                curveSlider.ApplyPalette(Palette);
                curveSlider.ValueChanged += delegate
                {
                    if (SuppressDisplayEvents) return;
                    double scale = Math.Round(curveSlider.Value / 100.0, 2);
                    curveLbl.Text = string.Format(CultureInfo.InvariantCulture, "Sensibilidad de curva: {0:F2}×", scale);
                    AppConfig.PcDisplayBrightConfig cfg = AppConfig.FindOrCreatePcDisplayConfig(screenKey, screenFriendly);
                    cfg.CurveScale = scale;
                    AppConfig.UpsertPcDisplayConfig(cfg);
                    DisplayBrightnessManager.ForceApplyNow(false);
                    ScheduleDisplayConfigSave();
                };
                card.Controls.Add(curveSlider);
                r.CurveSlider = curveSlider;

                Label maxLbl = new Label();
                maxLbl.Text = string.Format(CultureInfo.InvariantCulture, "Máximo oscurecimiento: {0}%", s.MaxDimPct);
                maxLbl.Font = BodyFont;
                maxLbl.ForeColor = Palette.Text;
                maxLbl.BackColor = Palette.Elevated;
                maxLbl.AutoSize = false;
                card.Controls.Add(maxLbl);
                r.MaxDimLbl = maxLbl;

                RoundedSlider maxSlider = new RoundedSlider();
                maxSlider.Minimum = 15;
                maxSlider.Maximum = 75;
                maxSlider.SetValueSilent(AppConfig.PcDisplayBrightConfig.ClampMaxDimPct(s.MaxDimPct));
                maxSlider.BackColor = Palette.Elevated;
                maxSlider.ApplyPalette(Palette);
                maxSlider.ValueChanged += delegate
                {
                    if (SuppressDisplayEvents) return;
                    int maxDim = AppConfig.PcDisplayBrightConfig.ClampMaxDimPct(maxSlider.Value);
                    maxLbl.Text = string.Format(CultureInfo.InvariantCulture, "Máximo oscurecimiento: {0}%", maxDim);
                    AppConfig.PcDisplayBrightConfig cfg = AppConfig.FindOrCreatePcDisplayConfig(screenKey, screenFriendly);
                    cfg.MaxDimPct = maxDim;
                    AppConfig.UpsertPcDisplayConfig(cfg);
                    DisplayBrightnessManager.ForceApplyNow(false);
                    ScheduleDisplayConfigSave();
                };
                card.Controls.Add(maxSlider);
                r.MaxDimSlider = maxSlider;

                DisplayScreenCards.Add(r);
            }
        }

        private FlatButton MakeDisplaySpeedButton(string text, string speedKey)
        {
            FlatButton btn = new FlatButton();
            btn.Text = text;
            btn.Variant = "segmented";
            btn.Font = BodyFont;
            btn.ApplyPalette(Palette);
            btn.Click += delegate { SetDisplayTransitionSpeed(speedKey); };
            DisplayGeneralCard.Controls.Add(btn);
            return btn;
        }

        private void SetDisplayTransitionSpeed(string speed)
        {
            if (SuppressDisplayEvents) return;
            string norm = AppConfig.NormalizePcBrightTransitionSpeed(speed);
            CurrentDisplayTransitionSpeed = norm;
            AppConfig.PcAutoBrightTransitionSpeed = norm;
            UpdateDisplaySpeedButtons();
            DisplayBrightnessManager.NotifyTransitionSpeedChanged();
            AppConfig.Save(Program.BaseDir);
            LayoutDisplayView();
            RefreshDisplayLiveStatus();
        }

        private void UpdateDisplaySpeedButtons()
        {
            string s = AppConfig.NormalizePcBrightTransitionSpeed(CurrentDisplayTransitionSpeed);
            SetSegmentedBtnActive(DisplaySpeedSlowBtn, s == "slow");
            SetSegmentedBtnActive(DisplaySpeedMediumBtn, s == "medium");
            SetSegmentedBtnActive(DisplaySpeedFastBtn, s == "fast");

            if (DisplaySpeedHintLbl != null)
            {
                double bSec;
                double dSec;
                double rMinMs;
                double rMaxMs;
                DisplayBrightnessManager.GetTransitionTimings(s, out bSec, out dSec, out rMinMs, out rMaxMs);
                string prefix;
                if (s == "slow") prefix = "Lenta: transición muy paulatina";
                else if (s == "medium") prefix = "Media: transición equilibrada";
                else prefix = "Rápida: transición ágil";
                DisplaySpeedHintLbl.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} de {1:0.#}–{2:0.#} s (retardo {3:0.#} s aclarar · {4:0.#} s oscurecer).",
                    prefix,
                    rMinMs / 1000.0,
                    rMaxMs / 1000.0,
                    bSec,
                    dSec
                );
            }
        }

        private void LoadDisplayUi()
        {
            if (DisplayRootTab == null) return;
            SuppressDisplayEvents = true;
            try
            {
                if (DisplayGlobalToggle != null) DisplayGlobalToggle.SetCheckedSilent(AppConfig.PcAutoBrightEnabled);
                if (DisplayIgnoreGamesToggle != null) DisplayIgnoreGamesToggle.SetCheckedSilent(AppConfig.PcAutoBrightIgnoreGamesPrimary);
                CurrentDisplayTransitionSpeed = AppConfig.NormalizePcBrightTransitionSpeed(AppConfig.PcAutoBrightTransitionSpeed);
                UpdateDisplaySpeedButtons();

                DisplayBrightnessManager.ManagerStatusSnapshot snap = DisplayBrightnessManager.GetStatusSnapshot();
                RebuildDisplayScreenCards(snap.Screens);
                ApplyDisplayStatusToControls(snap);
            }
            finally
            {
                SuppressDisplayEvents = false;
            }
            LayoutDisplayView();
        }

        private void RefreshDisplayLiveStatus()
        {
            if (DisplayRootTab == null || this.IsDisposed || this.Disposing) return;
            DisplayBrightnessManager.ManagerStatusSnapshot snap = DisplayBrightnessManager.GetStatusSnapshot();
            string sig = BuildScreenSignature(snap.Screens);
            if (!string.Equals(sig, LastScreenLayoutSignature, StringComparison.Ordinal))
            {
                SuppressDisplayEvents = true;
                try { RebuildDisplayScreenCards(snap.Screens); }
                finally { SuppressDisplayEvents = false; }
                LayoutDisplayView();
            }
            ApplyDisplayStatusToControls(snap);
        }

        private void ApplyDisplayStatusToControls(DisplayBrightnessManager.ManagerStatusSnapshot snap)
        {
            if (snap == null) return;

            if (DisplayGlobalToggle != null) DisplayGlobalToggle.SetCheckedSilent(snap.Enabled);
            if (DisplayIgnoreGamesToggle != null) DisplayIgnoreGamesToggle.SetCheckedSilent(snap.IgnoreGamesPrimary);
            string snapSpeed = AppConfig.NormalizePcBrightTransitionSpeed(snap.TransitionSpeed);
            if (!string.Equals(CurrentDisplayTransitionSpeed, snapSpeed, StringComparison.Ordinal))
            {
                CurrentDisplayTransitionSpeed = snapSpeed;
                UpdateDisplaySpeedButtons();
            }

            if (DisplayLuxReadoutLbl != null && DisplayLuxAgeLbl != null)
            {
                Color nextDotColor;
                string nextReadout;
                string nextAge;
                if (!snap.HasLux)
                {
                    nextDotColor = Palette.Muted;
                    nextReadout = "Luz del celular: esperando lectura...";
                    nextAge = "Abrí la app en el Xiaomi Mi A1 para enviar datos de luz ambiental.";
                }
                else
                {
                    double ageSec = Math.Max(0.0, (DateTime.UtcNow - snap.LastLuxUtc).TotalSeconds);
                    nextDotColor = (ageSec <= 25.0) ? Palette.Ok : Palette.Warn;
                    nextReadout = string.Format(CultureInfo.InvariantCulture, "Luz del celular: {0:F1} lux", snap.Lux);
                    string ageText;
                    if (ageSec < 2.0) ageText = "Actualizado recién";
                    else if (ageSec < 60.0) ageText = string.Format(CultureInfo.InvariantCulture, "Última lectura hace {0} s", (int)Math.Round(ageSec));
                    else ageText = string.Format(CultureInfo.InvariantCulture, "Última lectura hace {0} min", (int)Math.Round(ageSec / 60.0));
                    if (!snap.Enabled) ageText = ageText + " · Brillo automático desactivado";
                    nextAge = ageText;
                }
                if (!string.Equals(DisplayLuxReadoutLbl.Text, nextReadout, StringComparison.Ordinal))
                {
                    DisplayLuxReadoutLbl.Text = nextReadout;
                }
                if (!string.Equals(DisplayLuxAgeLbl.Text, nextAge, StringComparison.Ordinal))
                {
                    DisplayLuxAgeLbl.Text = nextAge;
                }
                if (DisplayLuxDotColor.ToArgb() != nextDotColor.ToArgb())
                {
                    DisplayLuxDotColor = nextDotColor;
                    if (DisplayLuxDot != null) DisplayLuxDot.Invalidate();
                }
            }

            if (DisplayGameOverrideBadge != null && DisplayGameOverrideLbl != null)
            {
                bool showGame = snap.GameOverridePrimary && snap.IgnoreGamesPrimary;
                if (DisplayGameOverrideBadge.Visible != showGame) DisplayGameOverrideBadge.Visible = showGame;
                if (showGame)
                {
                    string gName = string.IsNullOrEmpty(snap.RunningGameName) ? "Juego" : snap.RunningGameName;
                    if (gName.Length > 20) gName = gName.Substring(0, 19) + "…";
                    string badgeTxt = gName + " · 0%";
                    if (!string.Equals(DisplayGameOverrideLbl.Text, badgeTxt, StringComparison.Ordinal))
                    {
                        DisplayGameOverrideLbl.Text = badgeTxt;
                    }
                }
            }

            SuppressDisplayEvents = true;
            try
            {
                for (int i = 0; i < DisplayScreenCards.Count; i++)
                {
                    DisplayScreenCardRefs r = DisplayScreenCards[i];
                    DisplayBrightnessManager.ScreenStatusSnapshot s = null;
                    for (int j = 0; j < snap.Screens.Count; j++)
                    {
                        if (string.Equals(snap.Screens[j].Key, r.Key, StringComparison.OrdinalIgnoreCase))
                        {
                            s = snap.Screens[j];
                            break;
                        }
                    }
                    if (s == null) continue;

                    r.EnabledToggle.SetCheckedSilent(s.Enabled);
                    if (r.GameBadge.Visible != s.GameBlocked) r.GameBadge.Visible = s.GameBlocked;

                    string statusSuffix = "";
                    if (!snap.Enabled) statusSuffix = " · Desactivado";
                    else if (!s.Enabled) statusSuffix = " · Pantalla desactivada";
                    else if (s.GameBlocked) statusSuffix = " · Juego activo (sin atenuar)";
                    else if (s.Ramping) statusSuffix = " · Transición suave";
                    else if (s.HasPending) statusSuffix = string.Format(CultureInfo.InvariantCulture, " · Esperando ({0:F0}%)", s.PendingDimPct);

                    string liveTxt = string.Format(
                        CultureInfo.InvariantCulture,
                        "Atenuación actual: {0:F1}% · Objetivo: {1:F1}%{2}",
                        s.CurrentDimPct,
                        s.TargetDimPct,
                        statusSuffix
                    );
                    if (!string.Equals(r.LiveDimLbl.Text, liveTxt, StringComparison.Ordinal)) r.LiveDimLbl.Text = liveTxt;
                    r.DimBar.SetValues(s.CurrentDimPct, s.TargetDimPct);

                    string curveTxt = string.Format(CultureInfo.InvariantCulture, "Sensibilidad de curva: {0:F2}×", s.CurveScale);
                    if (!string.Equals(r.CurveLbl.Text, curveTxt, StringComparison.Ordinal)) r.CurveLbl.Text = curveTxt;
                    r.CurveSlider.SetValueSilent((int)Math.Round(AppConfig.PcDisplayBrightConfig.ClampCurveScale(s.CurveScale) * 100.0));

                    string maxTxt = string.Format(CultureInfo.InvariantCulture, "Máximo oscurecimiento: {0}%", s.MaxDimPct);
                    if (!string.Equals(r.MaxDimLbl.Text, maxTxt, StringComparison.Ordinal)) r.MaxDimLbl.Text = maxTxt;
                    r.MaxDimSlider.SetValueSilent(AppConfig.PcDisplayBrightConfig.ClampMaxDimPct(s.MaxDimPct));

                    bool controlsActive = snap.Enabled && s.Enabled;
                    if (r.CurveSlider.Enabled != controlsActive) r.CurveSlider.Enabled = controlsActive;
                    if (r.MaxDimSlider.Enabled != controlsActive) r.MaxDimSlider.Enabled = controlsActive;
                    Color nextAccent = (!controlsActive) ? Palette.BorderStrong : (s.GameBlocked ? Palette.Warn : (s.Primary ? Palette.Accent : Palette.Ok));
                    if (r.AccentBar.BackColor.ToArgb() != nextAccent.ToArgb()) r.AccentBar.BackColor = nextAccent;
                }
            }
            finally
            {
                SuppressDisplayEvents = false;
            }
        }

        private void LayoutDisplayView()
        {
            if (DisplayRootTab == null || DisplayColumn == null || DisplayGeneralCard == null || DisplayScreensCard == null) return;

            int pad = 28;
            int availW = DisplayRootTab.ClientSize.Width;
            int contentW = Math.Max(600, Math.Min(820, availW - pad * 2));
            int colW = Math.Max(availW, pad * 2 + contentW);
            int innerW = contentW - 40;

            DisplayColumn.SuspendLayout();
            try
            {
                DisplayPageTitleLbl.Location = new Point(pad, 18);
                int subH = MeasureWrappedHeight(DisplayPageSubLbl.Text, BodyFont, contentW);
                DisplayPageSubLbl.SetBounds(pad, 48, contentW, subH);

                int divY = Math.Max(74, 48 + subH + 10);
                DisplayPageDivider.SetBounds(pad, divY, contentW, 1);

                // Card 1: Control automático
                int genY = divY + 18;
                DisplayGeneralHeadingLbl.Location = new Point(20, 14);
                DisplayRefreshScreensBtn.SetBounds(contentW - 20 - 166, 12, 166, 30);

                DisplayGlobalToggle.SetBounds(20, 50, innerW, 28);
                DisplayIgnoreGamesToggle.SetBounds(20, 86, innerW, 28);
                int descH = MeasureWrappedHeight(DisplayIgnoreGamesDescLbl.Text, MetaFont, Math.Max(180, innerW - 47));
                DisplayIgnoreGamesDescLbl.SetBounds(67, 114, Math.Max(180, innerW - 47), descH);

                int speedRowY = 114 + descH + 12;
                DisplaySpeedLbl.SetBounds(20, speedRowY + 5, 190, 22);
                int btnW = 96;
                int btnH = 30;
                int btnGap = 8;
                int btnX = 216;
                DisplaySpeedSlowBtn.SetBounds(btnX, speedRowY, btnW, btnH);
                DisplaySpeedMediumBtn.SetBounds(btnX + btnW + btnGap, speedRowY, btnW, btnH);
                DisplaySpeedFastBtn.SetBounds(btnX + (btnW + btnGap) * 2, speedRowY, btnW, btnH);

                int speedHintY = speedRowY + 36;
                int speedHintH = MeasureWrappedHeight(DisplaySpeedHintLbl.Text, MetaFont, Math.Max(180, innerW));
                DisplaySpeedHintLbl.SetBounds(20, speedHintY, innerW, speedHintH);

                int genDivY = speedHintY + speedHintH + 12;
                DisplayGenDiv.SetBounds(20, genDivY, innerW, 1);

                int luxBoxY = genDivY + 14;
                int luxBoxH = 58;
                DisplayLuxBox.SetBounds(20, luxBoxY, innerW, luxBoxH);
                DisplayLuxDot.Location = new Point(16, 18);
                int badgeW = 166;
                int readoutW = Math.Max(180, innerW - 36 - badgeW - 24);
                DisplayLuxReadoutLbl.SetBounds(32, 12, readoutW, 20);
                DisplayLuxAgeLbl.SetBounds(32, 33, Math.Max(180, innerW - 48), 18);
                DisplayGameOverrideBadge.SetBounds(innerW - 14 - badgeW, 16, badgeW, 26);
                DisplayGameOverrideLbl.SetBounds(4, 2, badgeW - 8, 22);

                int genH = luxBoxY + luxBoxH + 18;
                DisplayGeneralCard.SetBounds(pad, genY, contentW, genH);

                // Card 2: Pantallas detectadas
                int scrCardY = genY + genH + 16;
                DisplayScreensHeadingLbl.Location = new Point(20, 14);
                int scrSubH = MeasureWrappedHeight(DisplayScreensSubLbl.Text, MetaFont, innerW);
                DisplayScreensSubLbl.SetBounds(20, 40, innerW, scrSubH);

                int cy = 40 + scrSubH + 14;
                if (DisplayScreenCards.Count == 0)
                {
                    DisplayNoScreensLbl.Location = new Point(20, cy + 4);
                    cy += 34;
                }
                else
                {
                    for (int i = 0; i < DisplayScreenCards.Count; i++)
                    {
                        DisplayScreenCardRefs r = DisplayScreenCards[i];
                        int cardH = 148;
                        r.Card.SetBounds(20, cy, innerW, cardH);
                        r.AccentBar.SetBounds(1, 1, 3, cardH - 2);

                        int leftX = 18;
                        int rightPad = 16;
                        r.NameLbl.Location = new Point(leftX, 12);
                        int nameRight = r.NameLbl.Left + r.NameLbl.PreferredWidth + 10;

                        r.PrimaryBadge.SetBounds(nameRight, 11, 74, 21);
                        r.PrimaryBadgeLbl.SetBounds(4, 1, 66, 18);
                        if (r.Primary)
                        {
                            nameRight += 82;
                        }
                        r.GameBadge.SetBounds(nameRight, 11, 128, 21);
                        r.GameBadgeLbl.SetBounds(4, 1, 120, 18);

                        r.EnabledToggle.SetBounds(innerW - rightPad - 104, 10, 104, 26);
                        r.DeviceLbl.SetBounds(leftX, 33, Math.Max(180, innerW - leftX - rightPad - 110), 17);

                        r.LiveDimLbl.SetBounds(leftX, 58, innerW - leftX - rightPad, 18);
                        r.DimBar.SetBounds(leftX, 78, innerW - leftX - rightPad, 8);

                        int colGap = 24;
                        int halfW = Math.Max(160, (innerW - leftX - rightPad - colGap) / 2);
                        r.CurveLbl.SetBounds(leftX, 95, halfW, 18);
                        r.CurveSlider.SetBounds(leftX, 114, halfW, 24);

                        int rightColX = leftX + halfW + colGap;
                        r.MaxDimLbl.SetBounds(rightColX, 95, halfW, 18);
                        r.MaxDimSlider.SetBounds(rightColX, 114, halfW, 24);

                        cy += cardH + 12;
                    }
                }

                int scrCardH = cy + 6;
                DisplayScreensCard.SetBounds(pad, scrCardY, contentW, scrCardH);

                int bottomY = scrCardY + scrCardH + 16;
                DisplayBottomSpacer.SetBounds(pad, bottomY, 10, 12);

                int totalH = bottomY + 20;
                if (DisplayColumn.Width != colW || DisplayColumn.Height != totalH)
                {
                    DisplayColumn.Size = new Size(colW, totalH);
                }
            }
            finally
            {
                DisplayColumn.ResumeLayout(false);
            }
        }

        private void ApplyDisplayTheme()
        {
            if (DisplayRootTab == null) return;
            DisplayRootTab.BackColor = Palette.Bg;
            if (DisplayColumn != null) DisplayColumn.BackColor = Palette.Bg;

            if (DisplayPageTitleLbl != null)
            {
                DisplayPageTitleLbl.ForeColor = Palette.Text;
                DisplayPageTitleLbl.BackColor = Palette.Bg;
            }
            if (DisplayPageSubLbl != null)
            {
                DisplayPageSubLbl.ForeColor = Palette.Muted;
                DisplayPageSubLbl.BackColor = Palette.Bg;
            }
            if (DisplayPageDivider != null) DisplayPageDivider.BackColor = Palette.Border;
            if (DisplayBottomSpacer != null) DisplayBottomSpacer.BackColor = Palette.Bg;

            if (DisplayGeneralCard != null)
            {
                DisplayGeneralCard.BackColor = Palette.Card;
                DisplayGeneralCard.FillColor = Palette.Card;
                DisplayGeneralCard.BorderColor = Palette.Border;
                DisplayGeneralCard.CornerRadius = Palette.CardRadius;
                DisplayGeneralCard.Invalidate();
            }
            if (DisplayGeneralHeadingLbl != null)
            {
                DisplayGeneralHeadingLbl.ForeColor = Palette.Text;
                DisplayGeneralHeadingLbl.BackColor = Palette.Card;
            }
            if (DisplayRefreshScreensBtn != null) DisplayRefreshScreensBtn.ApplyPalette(Palette);
            if (DisplayGlobalToggle != null) DisplayGlobalToggle.ApplyPalette(Palette);
            if (DisplayIgnoreGamesToggle != null) DisplayIgnoreGamesToggle.ApplyPalette(Palette);
            if (DisplayIgnoreGamesDescLbl != null)
            {
                DisplayIgnoreGamesDescLbl.ForeColor = Palette.Muted;
                DisplayIgnoreGamesDescLbl.BackColor = Palette.Card;
            }
            if (DisplaySpeedLbl != null)
            {
                DisplaySpeedLbl.ForeColor = Palette.Text;
                DisplaySpeedLbl.BackColor = Palette.Card;
            }
            if (DisplaySpeedHintLbl != null)
            {
                DisplaySpeedHintLbl.ForeColor = Palette.Muted;
                DisplaySpeedHintLbl.BackColor = Palette.Card;
            }
            UpdateDisplaySpeedButtons();
            if (DisplayGenDiv != null) DisplayGenDiv.BackColor = Palette.Border;

            if (DisplayLuxBox != null)
            {
                DisplayLuxBox.BackColor = Palette.Elevated;
                DisplayLuxBox.FillColor = Palette.Elevated;
                DisplayLuxBox.BorderColor = Palette.Border;
                DisplayLuxBox.CornerRadius = Palette.ControlRadius;
                DisplayLuxBox.Invalidate();
            }
            if (DisplayLuxDot != null)
            {
                DisplayLuxDot.BackColor = Palette.Elevated;
                DisplayLuxDot.Invalidate();
            }
            if (DisplayLuxReadoutLbl != null)
            {
                DisplayLuxReadoutLbl.ForeColor = Palette.Text;
                DisplayLuxReadoutLbl.BackColor = Palette.Elevated;
            }
            if (DisplayLuxAgeLbl != null)
            {
                DisplayLuxAgeLbl.ForeColor = Palette.Muted;
                DisplayLuxAgeLbl.BackColor = Palette.Elevated;
            }
            if (DisplayGameOverrideBadge != null)
            {
                DisplayGameOverrideBadge.BackColor = Palette.WarnBg;
                DisplayGameOverrideBadge.FillColor = Palette.WarnBg;
                DisplayGameOverrideBadge.BorderColor = Palette.Warn;
                DisplayGameOverrideBadge.CornerRadius = Palette.ControlRadius;
                DisplayGameOverrideBadge.Invalidate();
            }
            if (DisplayGameOverrideLbl != null)
            {
                DisplayGameOverrideLbl.ForeColor = Palette.Warn;
                DisplayGameOverrideLbl.BackColor = Palette.WarnBg;
            }

            if (DisplayScreensCard != null)
            {
                DisplayScreensCard.BackColor = Palette.Card;
                DisplayScreensCard.FillColor = Palette.Card;
                DisplayScreensCard.BorderColor = Palette.Border;
                DisplayScreensCard.CornerRadius = Palette.CardRadius;
                DisplayScreensCard.Invalidate();
            }
            if (DisplayScreensHeadingLbl != null)
            {
                DisplayScreensHeadingLbl.ForeColor = Palette.Text;
                DisplayScreensHeadingLbl.BackColor = Palette.Card;
            }
            if (DisplayScreensSubLbl != null)
            {
                DisplayScreensSubLbl.ForeColor = Palette.Muted;
                DisplayScreensSubLbl.BackColor = Palette.Card;
            }
            if (DisplayNoScreensLbl != null)
            {
                DisplayNoScreensLbl.ForeColor = Palette.Muted;
                DisplayNoScreensLbl.BackColor = Palette.Card;
            }

            for (int i = 0; i < DisplayScreenCards.Count; i++)
            {
                DisplayScreenCardRefs r = DisplayScreenCards[i];
                r.Card.BackColor = Palette.Elevated;
                r.Card.FillColor = Palette.Elevated;
                r.Card.BorderColor = Palette.Border;
                r.Card.CornerRadius = Palette.ControlRadius;
                r.Card.Invalidate();

                r.NameLbl.ForeColor = Palette.Text;
                r.NameLbl.BackColor = Palette.Elevated;
                r.DeviceLbl.ForeColor = Palette.Muted;
                r.DeviceLbl.BackColor = Palette.Elevated;
                r.LiveDimLbl.ForeColor = Palette.TextSecondary;
                r.LiveDimLbl.BackColor = Palette.Elevated;
                r.CurveLbl.ForeColor = Palette.Text;
                r.CurveLbl.BackColor = Palette.Elevated;
                r.MaxDimLbl.ForeColor = Palette.Text;
                r.MaxDimLbl.BackColor = Palette.Elevated;

                r.PrimaryBadge.BackColor = Palette.AccentDim;
                r.PrimaryBadge.FillColor = Palette.AccentDim;
                r.PrimaryBadge.BorderColor = Palette.Accent;
                r.PrimaryBadge.CornerRadius = Palette.ControlRadius;
                r.PrimaryBadgeLbl.ForeColor = Palette.Accent;
                r.PrimaryBadgeLbl.BackColor = Palette.AccentDim;

                r.GameBadge.BackColor = Palette.WarnBg;
                r.GameBadge.FillColor = Palette.WarnBg;
                r.GameBadge.BorderColor = Palette.Warn;
                r.GameBadge.CornerRadius = Palette.ControlRadius;
                r.GameBadgeLbl.ForeColor = Palette.Warn;
                r.GameBadgeLbl.BackColor = Palette.WarnBg;

                r.EnabledToggle.ApplyPalette(Palette);
                r.DimBar.ApplyPalette(Palette);
                r.CurveSlider.ApplyPalette(Palette);
                r.MaxDimSlider.ApplyPalette(Palette);
            }

            RefreshDisplayLiveStatus();
            LayoutDisplayView();
        }
    }
}
