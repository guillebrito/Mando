using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // ==================== TAB 7: AGENTES IA (ANTIGRAVITY BEES & FLOWERS) ====================
    partial class StatusForm : Form
    {
        private sealed class AgentFlowerSpec
        {
            public string Key;
            public string Title;
            public string Botanical;
            public string Description;
            public Color AccentColor;
            public Bitmap Sprite;

            public AgentFlowerSpec(string key, string title, string botanical, string description, Color accentColor)
            {
                Key = key;
                Title = title;
                Botanical = botanical;
                Description = description;
                AccentColor = accentColor;
            }
        }

        private sealed class DoubleBufferedCanvas : Panel
        {
            public DoubleBufferedCanvas()
            {
                this.DoubleBuffered = true;
                this.SetStyle(
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.UserPaint |
                    ControlStyles.ResizeRedraw,
                    true
                );
            }
        }

        private sealed class HiveGuideLegendItem
        {
            public int Number;
            public string Title;
            public string Description;

            public HiveGuideLegendItem(int number, string title, string description)
            {
                Number = number;
                Title = title;
                Description = description;
            }
        }

        private sealed class PixelGridPainter
        {
            private readonly int _w;
            private readonly int _h;
            private readonly Color?[,] _grid;
            private readonly List<Point> _order = new List<Point>();

            public PixelGridPainter(int w, int h)
            {
                _w = w;
                _h = h;
                _grid = new Color?[w, h];
            }

            public void Set(int x, int y, string hex)
            {
                if (x < 0 || y < 0 || x >= _w || y >= _h) return;
                Color col = UiPalette.TryParseHexColor(hex, Color.Magenta);
                if (!_grid[x, y].HasValue)
                {
                    _order.Add(new Point(x, y));
                }
                _grid[x, y] = col;
            }

            public void Rect(int x, int y, int rw, int rh, string hex)
            {
                for (int dy = 0; dy < rh; dy++)
                {
                    for (int dx = 0; dx < rw; dx++)
                    {
                        Set(x + dx, y + dy, hex);
                    }
                }
            }

            public void Pts(int[] coords, string hex)
            {
                for (int i = 0; i + 1 < coords.Length; i += 2)
                {
                    Set(coords[i], coords[i + 1], hex);
                }
            }

            public Bitmap ToBitmap(string outlineHex)
            {
                Bitmap bmp = new Bitmap(_w, _h, PixelFormat.Format32bppArgb);
                if (!string.IsNullOrEmpty(outlineHex))
                {
                    Color outline = UiPalette.TryParseHexColor(outlineHex, Color.Black);
                    for (int i = 0; i < _order.Count; i++)
                    {
                        Point p = _order[i];
                        int x = p.X;
                        int y = p.Y;
                        if (x > 0 && !_grid[x - 1, y].HasValue) bmp.SetPixel(x - 1, y, outline);
                        if (x + 1 < _w && !_grid[x + 1, y].HasValue) bmp.SetPixel(x + 1, y, outline);
                        if (y > 0 && !_grid[x, y - 1].HasValue) bmp.SetPixel(x, y - 1, outline);
                        if (y + 1 < _h && !_grid[x, y + 1].HasValue) bmp.SetPixel(x, y + 1, outline);
                    }
                }
                for (int i = 0; i < _order.Count; i++)
                {
                    Point p = _order[i];
                    Color? c = _grid[p.X, p.Y];
                    if (c.HasValue) bmp.SetPixel(p.X, p.Y, c.Value);
                }
                return bmp;
            }
        }

        private Panel AgentsRootTab;
        private Panel AgentsColumn;
        private Label AgentsPageTitleLbl;
        private Label AgentsPageSubLbl;
        private Panel AgentsPageDivider;

        // Card 1: Configuración
        private CardPanel AgentsConfigCard;
        private Label AgentsConfigHeadingLbl;
        private Label AgentsSaveFeedbackLbl;
        private FlatToggle AgentsEnabledToggle;
        private Label AgentsQueenCaptionLbl;
        private FlatInputHost AgentsQueenHost;
        private TextBox AgentsQueenBox;
        private Label AgentsQueenHintLbl;
        private FlatToggle AgentsShowTokensToggle;
        private FlatToggle AgentsQuotaAlertToggle;
        private Label AgentsQuotaPctLbl;
        private RoundedSlider AgentsQuotaPctSlider;
        private Label AgentsMaxFlowersLbl;
        private RoundedSlider AgentsMaxFlowersSlider;
        private Label AgentsSpeedLbl;
        private FlatButton AgentsSpeedSlowBtn;
        private FlatButton AgentsSpeedNormalBtn;
        private FlatButton AgentsSpeedFastBtn;
        private FlatToggle AgentsShowLabelsToggle;
        private Panel AgentsConfigDiv1;
        private Panel AgentsConfigDiv2;

        // Card 2: Estado en vivo y pruebas
        private CardPanel AgentsLiveCard;
        private Label AgentsLiveHeadingLbl;
        private Label AgentsLiveSubLbl;
        private CardPanel AgentsLiveBox;
        private Panel AgentsLiveDot;
        private Color AgentsLiveDotColor;
        private Label AgentsLivePrimaryLbl;
        private Label AgentsLiveSecondaryLbl;
        private CardPanel AgentsDemoBadge;
        private Label AgentsDemoBadgeLbl;
        private FlatButton AgentsDemoQueenBtn;
        private FlatButton AgentsDemoSwarmBtn;
        private FlatButton AgentsDemoStatesBtn;
        private FlatButton AgentsDemoFlowersBtn;
        private FlatButton AgentsDemoLiveBtn;

        // Card 3: Guía visual y referencia
        private CardPanel AgentsGuideCard;
        private Label AgentsGuideHeadingLbl;
        private Label AgentsGuideSubLbl;
        private FlatButton AgentsGuideHiveBtn;
        private FlatButton AgentsGuideFlowersBtn;
        private List<AgentFlowerSpec> AgentFlowerSpecs = new List<AgentFlowerSpec>();
        private Panel AgentsBottomSpacer;

        private System.Windows.Forms.Timer AgentsSaveTimer;
        private System.Windows.Forms.Timer AgentsLiveTimer;
        private System.Windows.Forms.Timer AgentsFeedbackClearTimer;
        private bool SuppressAgentsEvents = false;
        private string CurrentAgentFlightSpeed = "normal";
        private string LastAgentsDemoMode = null;
        private int AgentsRefreshInFlight = 0;

        private void StopAgentsTimersForShutdown()
        {
            if (AgentsLiveTimer != null)
            {
                try { AgentsLiveTimer.Stop(); } catch { }
            }
            if (AgentsFeedbackClearTimer != null)
            {
                try { AgentsFeedbackClearTimer.Stop(); } catch { }
            }
            if (AgentsSaveTimer != null)
            {
                bool pending = AgentsSaveTimer.Enabled;
                try { AgentsSaveTimer.Stop(); } catch { }
                if (pending)
                {
                    FlushAgentsConfigSave(false);
                }
            }
        }

        private void DisposeAgentsTimers()
        {
            StopAgentsTimersForShutdown();
            if (AgentsLiveTimer != null)
            {
                try { AgentsLiveTimer.Dispose(); } catch { }
                AgentsLiveTimer = null;
            }
            if (AgentsSaveTimer != null)
            {
                try { AgentsSaveTimer.Dispose(); } catch { }
                AgentsSaveTimer = null;
            }
            if (AgentsFeedbackClearTimer != null)
            {
                try { AgentsFeedbackClearTimer.Dispose(); } catch { }
                AgentsFeedbackClearTimer = null;
            }
            for (int i = 0; i < AgentFlowerSpecs.Count; i++)
            {
                Bitmap bmp = AgentFlowerSpecs[i].Sprite;
                if (bmp != null)
                {
                    try { bmp.Dispose(); } catch { }
                    AgentFlowerSpecs[i].Sprite = null;
                }
            }
        }

        private void SyncAgentsLiveTimerState()
        {
            if (AgentsLiveTimer == null) return;
            bool shouldRun = (this.Visible && ActiveTopTab == 7 && !this.IsDisposed && !this.Disposing);
            if (shouldRun && !AgentsLiveTimer.Enabled)
            {
                AgentsLiveTimer.Start();
            }
            else if (!shouldRun && AgentsLiveTimer.Enabled)
            {
                AgentsLiveTimer.Stop();
            }
        }

        private void ShowAgentsFeedback(string msg)
        {
            if (AgentsSaveFeedbackLbl == null || AgentsSaveFeedbackLbl.IsDisposed) return;
            AgentsSaveFeedbackLbl.Text = msg ?? "";
            AgentsSaveFeedbackLbl.ForeColor = Palette.Accent;
            if (AgentsFeedbackClearTimer == null)
            {
                AgentsFeedbackClearTimer = new System.Windows.Forms.Timer();
                AgentsFeedbackClearTimer.Interval = 2200;
                AgentsFeedbackClearTimer.Tick += delegate
                {
                    if (AgentsFeedbackClearTimer != null) AgentsFeedbackClearTimer.Stop();
                    if (AgentsSaveFeedbackLbl != null && !AgentsSaveFeedbackLbl.IsDisposed)
                    {
                        AgentsSaveFeedbackLbl.Text = "";
                    }
                };
            }
            AgentsFeedbackClearTimer.Stop();
            AgentsFeedbackClearTimer.Start();
        }

        private void FlushAgentsConfigSave(bool showFeedback)
        {
            try
            {
                AppConfig.Save(Program.BaseDir);
                AppConfig.InvalidateClientConfigCache();
                AntigravityMonitor.InvalidateCache();
                Program.InvalidateStatsCache();
                if (showFeedback) ShowAgentsFeedback("Guardado");
            }
            catch { }
        }

        private void ScheduleAgentsConfigSave()
        {
            if (AgentsSaveFeedbackLbl != null && !AgentsSaveFeedbackLbl.IsDisposed)
            {
                AgentsSaveFeedbackLbl.Text = "Guardando...";
                AgentsSaveFeedbackLbl.ForeColor = Palette.Muted;
            }
            if (AgentsSaveTimer == null)
            {
                AgentsSaveTimer = new System.Windows.Forms.Timer();
                AgentsSaveTimer.Interval = 320;
                AgentsSaveTimer.Tick += delegate
                {
                    if (AgentsSaveTimer != null) AgentsSaveTimer.Stop();
                    FlushAgentsConfigSave(true);
                };
            }
            AgentsSaveTimer.Stop();
            AgentsSaveTimer.Start();
        }

        private void BuildAgentsTab(Panel panel)
        {
            AgentsRootTab = panel;
            AgentsRootTab.AutoScroll = true;
            AgentsRootTab.BackColor = Palette.Bg;
            AgentsRootTab.Padding = new Padding(0);
            AgentsLiveDotColor = Palette.Muted;

            InitAgentFlowerSpecs();

            AgentsColumn = new Panel();
            AgentsColumn.Location = new Point(0, 0);
            AgentsColumn.Size = new Size(840, 1080);
            AgentsColumn.BackColor = Palette.Bg;
            AgentsRootTab.Controls.Add(AgentsColumn);

            AgentsPageTitleLbl = new Label();
            AgentsPageTitleLbl.Text = "Agentes IA";
            AgentsPageTitleLbl.Font = DisplayFont;
            AgentsPageTitleLbl.ForeColor = Palette.Text;
            AgentsPageTitleLbl.BackColor = Palette.Bg;
            AgentsPageTitleLbl.Location = new Point(28, 18);
            AgentsPageTitleLbl.AutoSize = true;
            AgentsColumn.Controls.Add(AgentsPageTitleLbl);

            AgentsPageSubLbl = new Label();
            AgentsPageSubLbl.Text = "Configurá las abejitas en vivo, la Abeja Reina, alertas de cuota, pruebas rápidas y el muestrario de flores.";
            AgentsPageSubLbl.Font = BodyFont;
            AgentsPageSubLbl.ForeColor = Palette.Muted;
            AgentsPageSubLbl.BackColor = Palette.Bg;
            AgentsPageSubLbl.AutoSize = false;
            AgentsColumn.Controls.Add(AgentsPageSubLbl);

            AgentsPageDivider = new Panel();
            AgentsPageDivider.Height = 1;
            AgentsPageDivider.BackColor = Palette.Border;
            AgentsColumn.Controls.Add(AgentsPageDivider);

            // ==================== CARD 1: CONFIGURACIÓN ====================
            AgentsConfigCard = new CardPanel();
            AgentsConfigCard.CornerRadius = Palette.CardRadius;
            AgentsConfigCard.BorderThickness = 1;
            AgentsConfigCard.BackColor = Palette.Card;
            AgentsConfigCard.FillColor = Palette.Card;
            AgentsConfigCard.BorderColor = Palette.Border;
            AgentsColumn.Controls.Add(AgentsConfigCard);

            AgentsConfigHeadingLbl = new Label();
            AgentsConfigHeadingLbl.Text = "Configuración de Agentes IA";
            AgentsConfigHeadingLbl.Font = TitleFont;
            AgentsConfigHeadingLbl.ForeColor = Palette.Text;
            AgentsConfigHeadingLbl.BackColor = Palette.Card;
            AgentsConfigHeadingLbl.AutoSize = true;
            AgentsConfigCard.Controls.Add(AgentsConfigHeadingLbl);

            AgentsSaveFeedbackLbl = new Label();
            AgentsSaveFeedbackLbl.Text = "";
            AgentsSaveFeedbackLbl.Font = MetaBoldFont;
            AgentsSaveFeedbackLbl.ForeColor = Palette.Accent;
            AgentsSaveFeedbackLbl.BackColor = Palette.Card;
            AgentsSaveFeedbackLbl.TextAlign = ContentAlignment.MiddleRight;
            AgentsSaveFeedbackLbl.AutoSize = false;
            AgentsConfigCard.Controls.Add(AgentsSaveFeedbackLbl);

            AgentsEnabledToggle = new FlatToggle();
            AgentsEnabledToggle.LabelText = "Activar visualizador de abejitas en el celular";
            AgentsEnabledToggle.Font = BodyBoldFont;
            AgentsEnabledToggle.ApplyPalette(Palette);
            AgentsEnabledToggle.CheckedChanged += delegate
            {
                if (SuppressAgentsEvents) return;
                AppConfig.AntigravityBeesEnabled = AgentsEnabledToggle.Checked;
                FlushAgentsConfigSave(true);
                RefreshAgentsLiveStatus();
            };
            AgentsConfigCard.Controls.Add(AgentsEnabledToggle);

            AgentsQueenCaptionLbl = new Label();
            AgentsQueenCaptionLbl.Text = "Apodo de la Abeja Reina";
            AgentsQueenCaptionLbl.Font = BodyFont;
            AgentsQueenCaptionLbl.ForeColor = Palette.Text;
            AgentsQueenCaptionLbl.BackColor = Palette.Card;
            AgentsQueenCaptionLbl.AutoSize = false;
            AgentsConfigCard.Controls.Add(AgentsQueenCaptionLbl);

            AgentsQueenBox = new TextBox();
            AgentsQueenBox.BorderStyle = BorderStyle.None;
            AgentsQueenBox.Font = BodyFont;
            AgentsQueenBox.MaxLength = 32;
            AgentsQueenBox.TextChanged += delegate
            {
                if (SuppressAgentsEvents) return;
                AppConfig.AntigravityQueenName = AppConfig.NormalizeQueenName(AgentsQueenBox.Text);
                ScheduleAgentsConfigSave();
            };
            AgentsQueenHost = new FlatInputHost();
            AgentsQueenHost.ApplyPalette(Palette);
            AgentsQueenHost.BindInput(AgentsQueenBox);
            AgentsConfigCard.Controls.Add(AgentsQueenHost);

            AgentsQueenHintLbl = new Label();
            AgentsQueenHintLbl.Text = "Si lo dejás vacío se usa «Abejita Reina».";
            AgentsQueenHintLbl.Font = MetaFont;
            AgentsQueenHintLbl.ForeColor = Palette.Muted;
            AgentsQueenHintLbl.BackColor = Palette.Card;
            AgentsQueenHintLbl.AutoSize = false;
            AgentsConfigCard.Controls.Add(AgentsQueenHintLbl);

            AgentsConfigDiv1 = new Panel();
            AgentsConfigDiv1.Height = 1;
            AgentsConfigDiv1.BackColor = Palette.Border;
            AgentsConfigCard.Controls.Add(AgentsConfigDiv1);

            AgentsShowTokensToggle = new FlatToggle();
            AgentsShowTokensToggle.LabelText = "Mostrar contador de tokens en colmena y pestaña";
            AgentsShowTokensToggle.Font = BodyFont;
            AgentsShowTokensToggle.ApplyPalette(Palette);
            AgentsShowTokensToggle.CheckedChanged += delegate
            {
                if (SuppressAgentsEvents) return;
                AppConfig.AntigravityShowTokens = AgentsShowTokensToggle.Checked;
                FlushAgentsConfigSave(true);
            };
            AgentsConfigCard.Controls.Add(AgentsShowTokensToggle);

            AgentsShowLabelsToggle = new FlatToggle();
            AgentsShowLabelsToggle.LabelText = "Mostrar etiquetas de tarea bajo cada abeja";
            AgentsShowLabelsToggle.Font = BodyFont;
            AgentsShowLabelsToggle.ApplyPalette(Palette);
            AgentsShowLabelsToggle.CheckedChanged += delegate
            {
                if (SuppressAgentsEvents) return;
                AppConfig.AntigravityShowTaskLabels = AgentsShowLabelsToggle.Checked;
                FlushAgentsConfigSave(true);
            };
            AgentsConfigCard.Controls.Add(AgentsShowLabelsToggle);

            AgentsQuotaAlertToggle = new FlatToggle();
            AgentsQuotaAlertToggle.LabelText = "Alertar cuota baja de IA";
            AgentsQuotaAlertToggle.Font = BodyFont;
            AgentsQuotaAlertToggle.ApplyPalette(Palette);
            AgentsQuotaAlertToggle.CheckedChanged += delegate
            {
                if (SuppressAgentsEvents) return;
                AppConfig.AntigravityQuotaAlertEnabled = AgentsQuotaAlertToggle.Checked;
                UpdateAgentsQuotaSliderEnabled();
                FlushAgentsConfigSave(true);
                RefreshAgentsLiveStatus();
            };
            AgentsConfigCard.Controls.Add(AgentsQuotaAlertToggle);

            AgentsQuotaPctLbl = new Label();
            AgentsQuotaPctLbl.Text = "Umbral de alerta de cuota: 20%";
            AgentsQuotaPctLbl.Font = BodyFont;
            AgentsQuotaPctLbl.ForeColor = Palette.Text;
            AgentsQuotaPctLbl.BackColor = Palette.Card;
            AgentsQuotaPctLbl.AutoSize = false;
            AgentsConfigCard.Controls.Add(AgentsQuotaPctLbl);

            AgentsQuotaPctSlider = new RoundedSlider();
            AgentsQuotaPctSlider.Minimum = 5;
            AgentsQuotaPctSlider.Maximum = 50;
            AgentsQuotaPctSlider.SetValueSilent(20);
            AgentsQuotaPctSlider.BackColor = Palette.Card;
            AgentsQuotaPctSlider.ApplyPalette(Palette);
            AgentsQuotaPctSlider.ValueChanged += delegate
            {
                if (SuppressAgentsEvents) return;
                int v = AppConfig.ClampQuotaAlertPct(AgentsQuotaPctSlider.Value);
                AgentsQuotaPctLbl.Text = string.Format(CultureInfo.InvariantCulture, "Umbral de alerta de cuota: {0}%", v);
                AppConfig.AntigravityQuotaAlertPct = v;
                ScheduleAgentsConfigSave();
            };
            AgentsConfigCard.Controls.Add(AgentsQuotaPctSlider);

            AgentsConfigDiv2 = new Panel();
            AgentsConfigDiv2.Height = 1;
            AgentsConfigDiv2.BackColor = Palette.Border;
            AgentsConfigCard.Controls.Add(AgentsConfigDiv2);

            AgentsMaxFlowersLbl = new Label();
            AgentsMaxFlowersLbl.Text = "Máximo de flores inactivas: 2";
            AgentsMaxFlowersLbl.Font = BodyFont;
            AgentsMaxFlowersLbl.ForeColor = Palette.Text;
            AgentsMaxFlowersLbl.BackColor = Palette.Card;
            AgentsMaxFlowersLbl.AutoSize = false;
            AgentsConfigCard.Controls.Add(AgentsMaxFlowersLbl);

            AgentsMaxFlowersSlider = new RoundedSlider();
            AgentsMaxFlowersSlider.Minimum = 0;
            AgentsMaxFlowersSlider.Maximum = 5;
            AgentsMaxFlowersSlider.SetValueSilent(2);
            AgentsMaxFlowersSlider.BackColor = Palette.Card;
            AgentsMaxFlowersSlider.ApplyPalette(Palette);
            AgentsMaxFlowersSlider.ValueChanged += delegate
            {
                if (SuppressAgentsEvents) return;
                int v = AppConfig.ClampMaxInactiveFlowers(AgentsMaxFlowersSlider.Value);
                AgentsMaxFlowersLbl.Text = string.Format(CultureInfo.InvariantCulture, "Máximo de flores inactivas: {0}", v);
                AppConfig.AntigravityMaxInactiveFlowers = v;
                ScheduleAgentsConfigSave();
            };
            AgentsConfigCard.Controls.Add(AgentsMaxFlowersSlider);

            AgentsSpeedLbl = new Label();
            AgentsSpeedLbl.Text = "Velocidad de vuelo";
            AgentsSpeedLbl.Font = BodyFont;
            AgentsSpeedLbl.ForeColor = Palette.Text;
            AgentsSpeedLbl.BackColor = Palette.Card;
            AgentsSpeedLbl.AutoSize = false;
            AgentsConfigCard.Controls.Add(AgentsSpeedLbl);

            AgentsSpeedSlowBtn = MakeAgentsSegmentedButton(AgentsConfigCard, "Lento", delegate { SetAgentsFlightSpeed("slow"); });
            AgentsSpeedNormalBtn = MakeAgentsSegmentedButton(AgentsConfigCard, "Normal", delegate { SetAgentsFlightSpeed("normal"); });
            AgentsSpeedFastBtn = MakeAgentsSegmentedButton(AgentsConfigCard, "Rápido", delegate { SetAgentsFlightSpeed("fast"); });

            // ==================== CARD 2: ESTADO EN VIVO Y PRUEBAS ====================
            AgentsLiveCard = new CardPanel();
            AgentsLiveCard.CornerRadius = Palette.CardRadius;
            AgentsLiveCard.BorderThickness = 1;
            AgentsLiveCard.BackColor = Palette.Card;
            AgentsLiveCard.FillColor = Palette.Card;
            AgentsLiveCard.BorderColor = Palette.Border;
            AgentsColumn.Controls.Add(AgentsLiveCard);

            AgentsLiveHeadingLbl = new Label();
            AgentsLiveHeadingLbl.Text = "Estado en vivo y Pruebas rápidas";
            AgentsLiveHeadingLbl.Font = TitleFont;
            AgentsLiveHeadingLbl.ForeColor = Palette.Text;
            AgentsLiveHeadingLbl.BackColor = Palette.Card;
            AgentsLiveHeadingLbl.AutoSize = true;
            AgentsLiveCard.Controls.Add(AgentsLiveHeadingLbl);

            AgentsLiveSubLbl = new Label();
            AgentsLiveSubLbl.Text = "Activá una vista de prueba directamente en el celular o volvé al seguimiento en vivo.";
            AgentsLiveSubLbl.Font = MetaFont;
            AgentsLiveSubLbl.ForeColor = Palette.Muted;
            AgentsLiveSubLbl.BackColor = Palette.Card;
            AgentsLiveSubLbl.AutoSize = false;
            AgentsLiveCard.Controls.Add(AgentsLiveSubLbl);

            AgentsLiveBox = new CardPanel();
            AgentsLiveBox.CornerRadius = Palette.ControlRadius;
            AgentsLiveBox.BorderThickness = 1;
            AgentsLiveBox.BackColor = Palette.Elevated;
            AgentsLiveBox.FillColor = Palette.Elevated;
            AgentsLiveBox.BorderColor = Palette.Border;
            AgentsLiveCard.Controls.Add(AgentsLiveBox);

            AgentsLiveDot = new Panel();
            AgentsLiveDot.Size = new Size(9, 9);
            AgentsLiveDot.BackColor = Palette.Elevated;
            AgentsLiveDot.Paint += delegate(object sender, PaintEventArgs e)
            {
                PaintStatusDot(e.Graphics, AgentsLiveDot.ClientRectangle, AgentsLiveDotColor);
            };
            AgentsLiveBox.Controls.Add(AgentsLiveDot);

            AgentsLivePrimaryLbl = new Label();
            AgentsLivePrimaryLbl.Text = "Sin datos en vivo";
            AgentsLivePrimaryLbl.Font = BodyBoldFont;
            AgentsLivePrimaryLbl.ForeColor = Palette.Text;
            AgentsLivePrimaryLbl.BackColor = Palette.Elevated;
            AgentsLivePrimaryLbl.AutoSize = false;
            AgentsLiveBox.Controls.Add(AgentsLivePrimaryLbl);

            AgentsLiveSecondaryLbl = new Label();
            AgentsLiveSecondaryLbl.Text = "Esperando actividad de Antigravity...";
            AgentsLiveSecondaryLbl.Font = MetaFont;
            AgentsLiveSecondaryLbl.ForeColor = Palette.Muted;
            AgentsLiveSecondaryLbl.BackColor = Palette.Elevated;
            AgentsLiveSecondaryLbl.AutoSize = false;
            AgentsLiveBox.Controls.Add(AgentsLiveSecondaryLbl);

            AgentsDemoBadge = new CardPanel();
            AgentsDemoBadge.CornerRadius = Palette.ControlRadius;
            AgentsDemoBadge.BorderThickness = 1;
            AgentsDemoBadge.BackColor = Palette.AccentDim;
            AgentsDemoBadge.FillColor = Palette.AccentDim;
            AgentsDemoBadge.BorderColor = Palette.Accent;
            AgentsDemoBadge.Visible = false;
            AgentsLiveBox.Controls.Add(AgentsDemoBadge);

            AgentsDemoBadgeLbl = new Label();
            AgentsDemoBadgeLbl.Text = "DEMO";
            AgentsDemoBadgeLbl.Font = MetaBoldFont;
            AgentsDemoBadgeLbl.ForeColor = Palette.Accent;
            AgentsDemoBadgeLbl.BackColor = Palette.AccentDim;
            AgentsDemoBadgeLbl.TextAlign = ContentAlignment.MiddleCenter;
            AgentsDemoBadgeLbl.AutoSize = false;
            AgentsDemoBadge.Controls.Add(AgentsDemoBadgeLbl);

            AgentsDemoQueenBtn = MakeAgentsSegmentedButton(AgentsLiveCard, "Probar Reina", delegate { SetAgentsRemoteDemo("queen"); });
            AgentsDemoSwarmBtn = MakeAgentsSegmentedButton(AgentsLiveCard, "Probar Enjambre", delegate { SetAgentsRemoteDemo("swarm"); });
            AgentsDemoStatesBtn = MakeAgentsSegmentedButton(AgentsLiveCard, "Esperando / Error", delegate { SetAgentsRemoteDemo("states"); });
            AgentsDemoFlowersBtn = MakeAgentsSegmentedButton(AgentsLiveCard, "Ver 10 Flores", delegate { SetAgentsRemoteDemo("flowers"); });
            AgentsDemoLiveBtn = MakeAgentsSegmentedButton(AgentsLiveCard, "Volver a Vivo", delegate { SetAgentsRemoteDemo(""); });

            // ==================== CARD 3: GUÍA VISUAL Y REFERENCIA ====================
            AgentsGuideCard = new CardPanel();
            AgentsGuideCard.CornerRadius = Palette.CardRadius;
            AgentsGuideCard.BorderThickness = 1;
            AgentsGuideCard.BackColor = Palette.Card;
            AgentsGuideCard.FillColor = Palette.Card;
            AgentsGuideCard.BorderColor = Palette.Border;
            AgentsColumn.Controls.Add(AgentsGuideCard);

            AgentsGuideHeadingLbl = new Label();
            AgentsGuideHeadingLbl.Text = "Guía visual y referencia";
            AgentsGuideHeadingLbl.Font = TitleFont;
            AgentsGuideHeadingLbl.ForeColor = Palette.Text;
            AgentsGuideHeadingLbl.BackColor = Palette.Card;
            AgentsGuideHeadingLbl.AutoSize = true;
            AgentsGuideCard.Controls.Add(AgentsGuideHeadingLbl);

            AgentsGuideSubLbl = new Label();
            AgentsGuideSubLbl.Text = "Abrí la guía anotada de la colmena móvil o el catálogo completo de flores por tarea.";
            AgentsGuideSubLbl.Font = MetaFont;
            AgentsGuideSubLbl.ForeColor = Palette.Muted;
            AgentsGuideSubLbl.BackColor = Palette.Card;
            AgentsGuideSubLbl.AutoSize = false;
            AgentsGuideCard.Controls.Add(AgentsGuideSubLbl);

            AgentsGuideHiveBtn = new FlatButton();
            AgentsGuideHiveBtn.Text = "Guía de la Colmena";
            AgentsGuideHiveBtn.Variant = "primary";
            AgentsGuideHiveBtn.Font = BodyBoldFont;
            AgentsGuideHiveBtn.ApplyPalette(Palette);
            AgentsGuideHiveBtn.Click += delegate { ShowHiveInfoGuideDialog(); };
            AgentsGuideCard.Controls.Add(AgentsGuideHiveBtn);

            AgentsGuideFlowersBtn = new FlatButton();
            AgentsGuideFlowersBtn.Text = "Ver las 10 flores";
            AgentsGuideFlowersBtn.Variant = "secondary";
            AgentsGuideFlowersBtn.Font = BodyBoldFont;
            AgentsGuideFlowersBtn.ApplyPalette(Palette);
            AgentsGuideFlowersBtn.Click += delegate { ShowFlowersCatalogDialog(); };
            AgentsGuideCard.Controls.Add(AgentsGuideFlowersBtn);

            AgentsBottomSpacer = new Panel();
            AgentsBottomSpacer.BackColor = Palette.Bg;
            AgentsColumn.Controls.Add(AgentsBottomSpacer);

            AgentsLiveTimer = new System.Windows.Forms.Timer();
            AgentsLiveTimer.Interval = 1000;
            AgentsLiveTimer.Tick += delegate
            {
                if (!this.Visible || ActiveTopTab != 7)
                {
                    AgentsLiveTimer.Stop();
                    return;
                }
                RefreshAgentsLiveStatus();
            };

            AgentsRootTab.Resize += delegate { LayoutAgentsView(); };
            AgentsRootTab.VisibleChanged += delegate
            {
                if (AgentsRootTab.Visible && ActiveTopTab == 7) RefreshAgentsLiveStatus();
                SyncAgentsLiveTimerState();
            };
            LayoutAgentsView();
        }

        private FlatButton MakeAgentsSegmentedButton(Control parent, string text, EventHandler onClick)
        {
            FlatButton btn = new FlatButton();
            btn.Text = text;
            btn.Variant = "segmented";
            btn.Font = BodyFont;
            btn.ApplyPalette(Palette);
            btn.Click += onClick;
            parent.Controls.Add(btn);
            return btn;
        }

        private void SetAgentsFlightSpeed(string speed)
        {
            string norm = AppConfig.NormalizeFlightSpeed(speed);
            CurrentAgentFlightSpeed = norm;
            AppConfig.AntigravityFlightSpeed = norm;
            UpdateAgentsSpeedButtons();
            FlushAgentsConfigSave(true);
        }

        private void UpdateAgentsSpeedButtons()
        {
            string s = AppConfig.NormalizeFlightSpeed(CurrentAgentFlightSpeed);
            SetSegmentedBtnActive(AgentsSpeedSlowBtn, s == "slow");
            SetSegmentedBtnActive(AgentsSpeedNormalBtn, s == "normal");
            SetSegmentedBtnActive(AgentsSpeedFastBtn, s == "fast");
        }

        private void SetSegmentedBtnActive(FlatButton btn, bool active)
        {
            if (btn == null) return;
            btn.Variant = active ? "segmented-active" : "segmented";
            btn.Font = active ? BodyBoldFont : BodyFont;
            btn.ApplyPalette(Palette);
            btn.Invalidate();
        }

        private void UpdateAgentsQuotaSliderEnabled()
        {
            bool on = AgentsQuotaAlertToggle != null && AgentsQuotaAlertToggle.Checked;
            if (AgentsQuotaPctSlider != null) AgentsQuotaPctSlider.Enabled = on;
            if (AgentsQuotaPctLbl != null) AgentsQuotaPctLbl.ForeColor = on ? Palette.Text : Palette.TextDisabled;
        }

        private void SetAgentsRemoteDemo(string mode)
        {
            try
            {
                AntigravityMonitor.SetRemoteDemoMode(mode ?? "");
            }
            catch { }
            UpdateAgentsDemoButtons(mode);
            RefreshAgentsLiveStatus();
        }

        private void UpdateAgentsDemoButtons(string activeMode)
        {
            string m = (activeMode ?? "").Trim().ToLowerInvariant();
            if (string.Equals(LastAgentsDemoMode, m, StringComparison.Ordinal)) return;
            LastAgentsDemoMode = m;
            SetSegmentedBtnActive(AgentsDemoQueenBtn, m == "queen");
            SetSegmentedBtnActive(AgentsDemoSwarmBtn, m == "swarm");
            SetSegmentedBtnActive(AgentsDemoStatesBtn, m == "states");
            SetSegmentedBtnActive(AgentsDemoFlowersBtn, m == "flowers");
            SetSegmentedBtnActive(AgentsDemoLiveBtn, m == "");
            SyncAgentsDemoButtonFonts();
        }

        private void SyncAgentsDemoButtonFonts()
        {
            if (AgentsDemoQueenBtn == null) return;
            bool compact = AgentsDemoQueenBtn.Width > 0 && AgentsDemoQueenBtn.Width < 126;
            Font demoFont = compact ? MetaFont : BodyFont;
            Font demoBoldFont = compact ? MetaBoldFont : BodyBoldFont;
            AgentsDemoQueenBtn.Font = (AgentsDemoQueenBtn.Variant == "segmented-active") ? demoBoldFont : demoFont;
            AgentsDemoSwarmBtn.Font = (AgentsDemoSwarmBtn.Variant == "segmented-active") ? demoBoldFont : demoFont;
            AgentsDemoStatesBtn.Font = (AgentsDemoStatesBtn.Variant == "segmented-active") ? demoBoldFont : demoFont;
            AgentsDemoFlowersBtn.Font = (AgentsDemoFlowersBtn.Variant == "segmented-active") ? demoBoldFont : demoFont;
            AgentsDemoLiveBtn.Font = (AgentsDemoLiveBtn.Variant == "segmented-active") ? demoBoldFont : demoFont;
        }

        private static string FormatRemoteDemoBadge(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "queen") return "DEMO · REINA";
            if (m == "swarm") return "DEMO · ENJAMBRE";
            if (m == "states") return "DEMO · ESTADOS";
            if (m == "flowers") return "DEMO · 10 FLORES";
            return "";
        }

        private void LoadAgentsUi()
        {
            if (AgentsRootTab == null) return;
            SuppressAgentsEvents = true;
            try
            {
                if (AgentsEnabledToggle != null) AgentsEnabledToggle.SetCheckedSilent(AppConfig.AntigravityBeesEnabled);
                string queen = AppConfig.NormalizeQueenName(AppConfig.AntigravityQueenName);
                if (AgentsQueenBox != null) AgentsQueenBox.Text = queen;
                if (AgentsShowTokensToggle != null) AgentsShowTokensToggle.SetCheckedSilent(AppConfig.AntigravityShowTokens);
                if (AgentsShowLabelsToggle != null) AgentsShowLabelsToggle.SetCheckedSilent(AppConfig.AntigravityShowTaskLabels);
                if (AgentsQuotaAlertToggle != null) AgentsQuotaAlertToggle.SetCheckedSilent(AppConfig.AntigravityQuotaAlertEnabled);

                int qPct = AppConfig.ClampQuotaAlertPct(AppConfig.AntigravityQuotaAlertPct);
                if (AgentsQuotaPctSlider != null) AgentsQuotaPctSlider.SetValueSilent(qPct);
                if (AgentsQuotaPctLbl != null) AgentsQuotaPctLbl.Text = string.Format(CultureInfo.InvariantCulture, "Umbral de alerta de cuota: {0}%", qPct);

                int maxF = AppConfig.ClampMaxInactiveFlowers(AppConfig.AntigravityMaxInactiveFlowers);
                if (AgentsMaxFlowersSlider != null) AgentsMaxFlowersSlider.SetValueSilent(maxF);
                if (AgentsMaxFlowersLbl != null) AgentsMaxFlowersLbl.Text = string.Format(CultureInfo.InvariantCulture, "Máximo de flores inactivas: {0}", maxF);

                CurrentAgentFlightSpeed = AppConfig.NormalizeFlightSpeed(AppConfig.AntigravityFlightSpeed);
                UpdateAgentsSpeedButtons();
                UpdateAgentsQuotaSliderEnabled();
            }
            finally
            {
                SuppressAgentsEvents = false;
            }
            LastAgentsDemoMode = null;
            RefreshAgentsLiveStatus();
            LayoutAgentsView();
        }

        private void RefreshAgentsLiveStatus()
        {
            if (AgentsRootTab == null || this.IsDisposed || this.Disposing) return;
            if (!this.IsHandleCreated)
            {
                // Initial call before form handle exists: apply lightweight remote mode state without blocking I/O.
                string initialMode = "";
                try { initialMode = AntigravityMonitor.GetRemoteDemoMode(); } catch { }
                ApplyAgentsLiveSummary(null, initialMode);
                return;
            }
            if (Interlocked.CompareExchange(ref AgentsRefreshInFlight, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                AntigravityMonitor.LiveSummary sum = null;
                string remoteMode = "";
                try
                {
                    sum = AntigravityMonitor.GetLiveSummary();
                    remoteMode = AntigravityMonitor.GetRemoteDemoMode();
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref AgentsRefreshInFlight, 0);
                }

                if (this.IsDisposed || this.Disposing || !this.IsHandleCreated) return;
                try
                {
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        if (this.IsDisposed || this.Disposing) return;
                        ApplyAgentsLiveSummary(sum, remoteMode);
                    }));
                }
                catch { }
            });
        }

        private void ApplyAgentsLiveSummary(AntigravityMonitor.LiveSummary sum, string remoteMode)
        {
            if (AgentsRootTab == null || this.IsDisposed || this.Disposing) return;

            if (sum != null && !string.IsNullOrEmpty(sum.RemoteDemoMode))
            {
                remoteMode = sum.RemoteDemoMode;
            }
            string demoNorm = (remoteMode ?? "").Trim().ToLowerInvariant();
            UpdateAgentsDemoButtons(demoNorm);

            string badgeText = FormatRemoteDemoBadge(demoNorm);
            bool badgeVisibilityChanged = false;
            if (AgentsDemoBadge != null && AgentsDemoBadgeLbl != null)
            {
                bool showBadge = !string.IsNullOrEmpty(badgeText);
                if (AgentsDemoBadge.Visible != showBadge)
                {
                    AgentsDemoBadge.Visible = showBadge;
                    badgeVisibilityChanged = true;
                }
                if (showBadge && !string.Equals(AgentsDemoBadgeLbl.Text, badgeText, StringComparison.Ordinal))
                {
                    AgentsDemoBadgeLbl.Text = badgeText;
                }
            }

            if (AgentsLivePrimaryLbl != null && AgentsLiveSecondaryLbl != null)
            {
                bool beesOn = AppConfig.AntigravityBeesEnabled;
                Color nextDotColor;
                string nextPrimary;
                string nextSecondary = AgentsLiveSecondaryLbl.Text;

                if (!beesOn)
                {
                    nextDotColor = Palette.Muted;
                    nextPrimary = "Visualizador desactivado en el celular";
                    nextSecondary = "Activá el interruptor superior para mostrar la colmena en la pantalla móvil.";
                }
                else if (sum == null)
                {
                    nextDotColor = Palette.Muted;
                    nextPrimary = "Estado no disponible";
                    nextSecondary = "Sin respuesta de AntigravityMonitor.";
                }
                else if (!string.IsNullOrEmpty(demoNorm))
                {
                    nextDotColor = Palette.Accent;
                    string proj = string.IsNullOrEmpty(sum.Project) ? "Vista previa" : sum.Project;
                    nextPrimary = string.Format(CultureInfo.InvariantCulture, "Modo prueba activo · {0}", proj);
                    nextSecondary = "Mostrando simulación en el celular. Tocá «Volver a Vivo» para regresar al estado real.";
                }
                else if (sum.Active)
                {
                    nextDotColor = sum.QuotaLow ? Palette.Warn : Palette.Ok;
                    string proj = string.IsNullOrEmpty(sum.Project) ? "Antigravity" : sum.Project;
                    string cntLabel = sum.Count == 1 ? "1 agente activo" : string.Format(CultureInfo.InvariantCulture, "{0} agentes activos", sum.Count);
                    nextPrimary = string.Format(CultureInfo.InvariantCulture, "En vivo · {0} · {1}", cntLabel, proj);
                }
                else
                {
                    nextDotColor = sum.QuotaLow ? Palette.Warn : Palette.Muted;
                    nextPrimary = "En espera · Sin agentes activos";
                }

                if (beesOn && sum != null && string.IsNullOrEmpty(demoNorm))
                {
                    List<string> parts = new List<string>();
                    if (!string.IsNullOrEmpty(sum.TokensLabel))
                    {
                        parts.Add("Tokens: " + sum.TokensLabel);
                    }
                    if (sum.QuotaPct > 0 || sum.QuotaLow)
                    {
                        string qPart = string.Format(CultureInfo.InvariantCulture, "Cuota: {0}%", sum.QuotaPct);
                        if (!string.IsNullOrEmpty(sum.QuotaResetsLocal))
                        {
                            qPart = qPart + " (reinicia " + sum.QuotaResetsLocal + ")";
                        }
                        if (sum.QuotaLow) qPart = qPart + " · Alerta baja";
                        parts.Add(qPart);
                    }
                    if (!string.IsNullOrEmpty(sum.Mode))
                    {
                        parts.Add("Modo: " + sum.Mode);
                    }
                    nextSecondary = parts.Count > 0
                        ? string.Join(" · ", parts.ToArray())
                        : "Colmena en reposo esperando actividad.";
                }

                if (!string.Equals(AgentsLivePrimaryLbl.Text, nextPrimary, StringComparison.Ordinal))
                {
                    AgentsLivePrimaryLbl.Text = nextPrimary;
                }
                if (!string.Equals(AgentsLiveSecondaryLbl.Text, nextSecondary, StringComparison.Ordinal))
                {
                    AgentsLiveSecondaryLbl.Text = nextSecondary;
                }
                if (AgentsLiveDotColor.ToArgb() != nextDotColor.ToArgb())
                {
                    AgentsLiveDotColor = nextDotColor;
                    if (AgentsLiveDot != null) AgentsLiveDot.Invalidate();
                }
            }

            if (badgeVisibilityChanged)
            {
                LayoutAgentsLiveBoxBadge();
            }
        }

        private void LayoutAgentsLiveBoxBadge()
        {
            if (AgentsLiveBox == null || AgentsDemoBadge == null || AgentsLivePrimaryLbl == null) return;
            int boxW = AgentsLiveBox.Width;
            int badgeW = 148;
            if (AgentsDemoBadge.Visible)
            {
                AgentsDemoBadge.SetBounds(boxW - 14 - badgeW, 16, badgeW, 26);
                AgentsDemoBadgeLbl.SetBounds(4, 2, badgeW - 8, 22);
                AgentsLivePrimaryLbl.Size = new Size(Math.Max(160, boxW - 36 - badgeW - 22), 20);
            }
            else
            {
                AgentsLivePrimaryLbl.Size = new Size(Math.Max(160, boxW - 48), 20);
            }
        }

        private void InitAgentFlowerSpecs()
        {
            for (int i = 0; i < AgentFlowerSpecs.Count; i++)
            {
                Bitmap oldBmp = AgentFlowerSpecs[i].Sprite;
                if (oldBmp != null)
                {
                    try { oldBmp.Dispose(); } catch { }
                    AgentFlowerSpecs[i].Sprite = null;
                }
            }
            AgentFlowerSpecs.Clear();
            AgentFlowerSpecs.Add(new AgentFlowerSpec("rose", "Diseño UI", "Rosa magenta", "CSS, HTML, WinForms, íconos y estilos", Color.FromArgb(236, 72, 153)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("bluebell", "Backend", "Campanilla azul", "C#, servidor, endpoints, JSON y lógica PC", Color.FromArgb(59, 130, 246)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("lotus", "Lógica UI", "Loto esmeralda", "JavaScript móvil, eventos y animaciones", Color.FromArgb(16, 185, 129)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("daisy", "Android", "Margarita lima", "Java, Gradle, APK y puente Android/ADB", Color.FromArgb(163, 230, 53)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("forgetmenot", "Investigando", "Nomeolvides celeste", "Lectura de código, búsquedas y web", Color.FromArgb(56, 189, 248)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("tulip", "Compilando", "Tulipán naranja", "build.ps1, csc.exe y Gradle build", Color.FromArgb(249, 115, 22)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("lavender", "Verificando", "Lavanda violeta", "Pruebas en vivo, logcat y validación", Color.FromArgb(167, 139, 250)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("orchid", "Docs / Git", "Orquídea turquesa", "README.md, notas y comandos Git", Color.FromArgb(20, 184, 166)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("sunflower", "Planificando", "Girasol dorado", "Planes, pasos y decisiones técnicas", Color.FromArgb(250, 204, 21)));
            AgentFlowerSpecs.Add(new AgentFlowerSpec("cosmic", "Otras cosas giga secretas", "Flor cósmica nocturna", "Tareas especiales o herramientas sin flor propia", Color.FromArgb(129, 140, 248)));

            for (int i = 0; i < AgentFlowerSpecs.Count; i++)
            {
                AgentFlowerSpecs[i].Sprite = RenderAgentFlowerBitmap(AgentFlowerSpecs[i].Key);
            }
        }

        private static void PaintAlertExclamationBadge(Graphics g, RectangleF bounds, Color fill, Color border, Color textColor, Font font)
        {
            using (SolidBrush br = new SolidBrush(fill))
            {
                g.FillEllipse(br, bounds);
            }
            if (border.A > 0)
            {
                using (Pen pen = new Pen(border, 1.5f))
                {
                    g.DrawEllipse(pen, bounds);
                }
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(textColor))
                {
                    g.DrawString("!", font, tb, new RectangleF(bounds.X, bounds.Y + 0.5f, bounds.Width, bounds.Height), sf);
                }
            }
        }

        private static void PaintCalloutNumberBadge(Graphics g, float cx, float cy, float radius, int number, Color fill, Color ring, Color textColor, Font font)
        {
            RectangleF r = new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f);
            using (SolidBrush br = new SolidBrush(fill))
            {
                g.FillEllipse(br, r);
            }
            using (Pen pen = new Pen(ring, 1.75f))
            {
                g.DrawEllipse(pen, r);
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(textColor))
                {
                    g.DrawString(number.ToString(CultureInfo.InvariantCulture), font, tb, new RectangleF(r.X, r.Y + 0.5f, r.Width, r.Height), sf);
                }
            }
        }

        private static void FillAndDrawRoundedRect(Graphics g, Rectangle r, int radius, Color fill, Color border, float borderWidth)
        {
            using (GraphicsPath path = ThemeHelper.CreateRoundedRect(r, radius))
            {
                if (fill.A > 0)
                {
                    using (SolidBrush br = new SolidBrush(fill))
                    {
                        g.FillPath(br, path);
                    }
                }
                if (border.A > 0 && borderWidth > 0f)
                {
                    using (Pen pen = new Pen(border, borderWidth))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
        }

        private static Bitmap RenderHiveSkepBitmap()
        {
            Bitmap bmp = new Bitmap(24, 26, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.SmoothingMode = SmoothingMode.None;

                Action<int, int, int, int, string> rect = delegate(int x, int y, int w, int h, string hex)
                {
                    using (SolidBrush b = new SolidBrush(UiPalette.TryParseHexColor(hex, Color.Magenta)))
                    {
                        g.FillRectangle(b, x, y, w, h);
                    }
                };

                // Branch stub across top with warm bark highlight & green leaves
                rect(2, 2, 20, 2, "#3B2313");
                rect(10, 4, 4, 2, "#3B2313");
                rect(3, 2, 17, 1, "#6E4527");
                rect(5, 2, 6, 1, "#8A5B36");
                rect(11, 4, 2, 1, "#8A5B36");
                rect(18, 1, 2, 1, "#15803D");
                rect(19, 0, 2, 1, "#15803D");
                rect(19, 1, 1, 1, "#4ADE80");
                rect(20, 0, 1, 1, "#4ADE80");
                rect(4, 1, 2, 1, "#166534");
                rect(3, 0, 2, 1, "#22C55E");

                // Golden skep beehive (5 woven rounded tiers)
                Color ol = UiPalette.TryParseHexColor("#422006", Color.Black);
                Color sh = UiPalette.TryParseHexColor("#B45309", Color.Brown);
                Color mid = UiPalette.TryParseHexColor("#F59E0B", Color.Orange);
                Color hi = UiPalette.TryParseHexColor("#FCD34D", Color.Gold);
                Color spec = UiPalette.TryParseHexColor("#FEF08A", Color.LightYellow);

                int[] ty = new int[] { 5, 9, 13, 17, 21 };
                int[] tx0 = new int[] { 8, 5, 3, 3, 5 };
                int[] tx1 = new int[] { 15, 18, 20, 20, 18 };
                int th = 4;

                for (int ti = 0; ti < ty.Length; ti++)
                {
                    int yStart = ty[ti];
                    for (int y = yStart; y < yStart + th; y++)
                    {
                        int inset = (y == yStart || y == yStart + th - 1) ? 1 : 0;
                        int rx0 = tx0[ti] + inset;
                        int rx1 = tx1[ti] - inset;
                        for (int x = rx0; x <= rx1; x++)
                        {
                            bool isEdge = (x == rx0 || x == rx1 || (ti == 0 && y == yStart) || (ti == ty.Length - 1 && y == yStart + th - 1));
                            Color col;
                            if (isEdge) col = ol;
                            else if (y == yStart) col = (x < 11) ? spec : hi;
                            else if (y == yStart + th - 1) col = sh;
                            else if (x < 9) col = hi;
                            else if (x > 15) col = sh;
                            else col = mid;
                            bmp.SetPixel(x, y, col);
                        }
                    }
                    if (ti < ty.Length - 1)
                    {
                        rect(tx0[ti] + 1, yStart + th - 1, tx1[ti] - tx0[ti] - 1, 1, "#422006");
                        rect(tx0[ti] + 3, yStart + 1, 1, 1, "#D97706");
                        rect(tx1[ti] - 3, yStart + 2, 1, 1, "#D97706");
                    }
                }

                // Crown/medallion emblem right above entrance
                rect(11, 13, 2, 1, "#FEF08A");
                rect(10, 14, 4, 1, "#B45309");
                rect(11, 14, 2, 1, "#FCD34D");

                // Dark honey entrance arch
                rect(10, 16, 4, 1, "#18100A");
                rect(9, 17, 6, 5, "#18100A");
                rect(10, 22, 4, 1, "#18100A");
                rect(10, 19, 4, 3, "#F59E0B");
                rect(11, 18, 2, 3, "#FCD34D");
                rect(11, 19, 2, 1, "#FEF9C3");
                rect(10, 21, 1, 1, "#D97706");
                rect(13, 21, 1, 1, "#D97706");

                // Glistening honey drop on lower-right rim
                rect(16, 22, 1, 2, "#FDE68A");
                rect(16, 24, 1, 1, "#F59E0B");
                rect(17, 23, 1, 1, "#F59E0B");
                rect(16, 25, 1, 1, "#B45309");
            }
            return bmp;
        }

        private void PaintHiveInfoMockup(Graphics g, Size size, Bitmap hiveBmp, Dictionary<string, Font> fonts)
        {
            g.Clear(Palette.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color cardBg = Color.FromArgb(10, 14, 20);          // #0A0E14
            Color cardBorder = Color.FromArgb(128, 245, 158, 11);
            Color tileBg = Color.FromArgb(17, 22, 31);          // #11161F
            Color tileBorder = Color.FromArgb(36, 46, 61);      // #242E3D
            Color textMain = Color.FromArgb(248, 250, 252);     // #F8FAFC
            Color textMuted = Color.FromArgb(148, 163, 184);    // #94A3B8
            Color textDim = Color.FromArgb(100, 116, 139);      // #64748B
            Color amber = Color.FromArgb(245, 158, 11);         // #F59E0B
            Color amberBright = Color.FromArgb(251, 191, 36);   // #FBBF24
            Color amberSoft = Color.FromArgb(253, 230, 138);    // #FDE68A
            Color badgeFill = Color.FromArgb(245, 158, 11);
            Color badgeText = Color.FromArgb(15, 12, 6);

            // Outer OLED modal card (#hiveInfoModal)
            Rectangle cardRect = new Rectangle(18, 14, 368, 496);
            FillAndDrawRoundedRect(g, cardRect, 18, cardBg, cardBorder, 1.3f);

            // Soft golden ambient glow behind hive icon
            using (GraphicsPath cardClip = ThemeHelper.CreateRoundedRect(cardRect, 18))
            using (GraphicsPath glowPath = new GraphicsPath())
            {
                glowPath.AddEllipse(18, 14, 130, 108);
                using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                {
                    pgb.CenterColor = Color.FromArgb(34, 245, 158, 11);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, 245, 158, 11) };
                    g.SetClip(cardClip);
                    g.FillPath(pgb, glowPath);
                    g.ResetClip();
                }
            }

            // Header: pixel-art Colmena icon (NearestNeighbor) + yellow '!' badge
            Rectangle hiveDst = new Rectangle(34, 30, 40, 44);
            if (hiveBmp != null)
            {
                InterpolationMode prevInterp = g.InterpolationMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                SmoothingMode prevSmooth = g.SmoothingMode;
                try
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.SmoothingMode = SmoothingMode.None;
                    g.DrawImage(hiveBmp, hiveDst);
                }
                finally
                {
                    g.InterpolationMode = prevInterp;
                    g.PixelOffsetMode = prevOffset;
                    g.SmoothingMode = prevSmooth;
                }
            }
            PaintAlertExclamationBadge(
                g,
                new RectangleF(62, 23, 18, 18),
                Color.FromArgb(250, 204, 21),
                cardBg,
                Color.FromArgb(24, 16, 4),
                fonts["badgeBold"]
            );

            // Project, Title, Meta
            using (SolidBrush brAmber = new SolidBrush(amberBright))
            using (SolidBrush brMain = new SolidBrush(textMain))
            using (SolidBrush brMuted = new SolidBrush(textMuted))
            using (SolidBrush brDim = new SolidBrush(textDim))
            using (SolidBrush brSoft = new SolidBrush(amberSoft))
            using (SolidBrush brOk = new SolidBrush(Color.FromArgb(74, 222, 128)))
            {
                g.DrawString("PCMONITOR", fonts["proj"], brAmber, 84, 29);
                g.DrawString("Colmena Antigravity", fonts["title"], brMain, 84, 43);
                g.DrawString("Enjambre · 4 IA · Ronda 1m 24s", fonts["meta"], brMuted, 84, 62);

                // Close pill button
                Rectangle closeRect = new Rectangle(344, 32, 26, 26);
                FillAndDrawRoundedRect(g, closeRect, 13, Color.FromArgb(22, 27, 34), Color.FromArgb(51, 65, 85), 1f);
                using (StringFormat sfC = new StringFormat())
                {
                    sfC.Alignment = StringAlignment.Center;
                    sfC.LineAlignment = StringAlignment.Center;
                    g.DrawString("✕", fonts["close"], brMuted, new RectangleF(closeRect.X, closeRect.Y, closeRect.Width, closeRect.Height), sfC);
                }

                // Hero row (2 cards)
                Rectangle heroCtx = new Rectangle(34, 92, 163, 90);
                Rectangle heroRnd = new Rectangle(207, 92, 163, 90);
                FillAndDrawRoundedRect(g, heroCtx, 12, tileBg, tileBorder, 1f);
                FillAndDrawRoundedRect(g, heroRnd, 12, tileBg, tileBorder, 1f);

                // Hero 1: Contexto actual
                g.DrawString("Contexto actual", fonts["heroLbl"], brMuted, 46, 102);
                g.DrawString("398k ctx", fonts["heroVal"], brAmber, 45, 118);
                Rectangle barTrack = new Rectangle(46, 147, 139, 7);
                FillAndDrawRoundedRect(g, barTrack, 3, Color.FromArgb(30, 41, 59), Color.Transparent, 0f);
                Rectangle barFill = new Rectangle(46, 147, 56, 7);
                using (GraphicsPath bp = ThemeHelper.CreateRoundedRect(barFill, 3))
                using (LinearGradientBrush lgb = new LinearGradientBrush(barFill, amber, amberBright, 0f))
                {
                    g.FillPath(lgb, bp);
                }
                g.DrawString("Conviene /compact pronto", fonts["heroSub"], brSoft, 46, 159);

                // Hero 2: Ronda actual (sin caché)
                g.DrawString("Ronda actual (sin caché)", fonts["heroLblSm"], brMuted, 218, 102);
                g.DrawString("18k", fonts["heroVal"], brMain, 217, 118);
                g.DrawString("↓ 14k · ↑ 4k · 5 pasos", fonts["meta"], brMuted, 218, 146);
                g.DrawString("Desde tu último mensaje", fonts["heroSub"], brDim, 218, 162);

                // Amber recommendation banner
                Rectangle bannerRect = new Rectangle(34, 194, 336, 34);
                FillAndDrawRoundedRect(g, bannerRect, 10, Color.FromArgb(44, 32, 12), Color.FromArgb(180, 245, 158, 11), 1f);
                PaintAlertExclamationBadge(
                    g,
                    new RectangleF(44, 203, 16, 16),
                    Color.FromArgb(250, 204, 21),
                    Color.Transparent,
                    Color.FromArgb(28, 18, 4),
                    fonts["badgeSm"]
                );
                g.DrawString("Conviene /compact o abrir una nueva conversación", fonts["banner"], brSoft, 66, 204);

                // 3-pill strip (weighted so "Sesión total" fits comfortably without clipping)
                Rectangle p1 = new Rectangle(34, 240, 86, 48);
                Rectangle p2 = new Rectangle(128, 240, 106, 48);
                Rectangle p3 = new Rectangle(242, 240, 128, 48);
                FillAndDrawRoundedRect(g, p1, 10, tileBg, tileBorder, 1f);
                FillAndDrawRoundedRect(g, p2, 10, tileBg, tileBorder, 1f);
                FillAndDrawRoundedRect(g, p3, 10, tileBg, tileBorder, 1f);

                g.DrawString("Cuota IA", fonts["pillK"], brMuted, 44, 248);
                g.DrawString("OK", fonts["pillV"], brOk, 44, 264);

                g.DrawString("Caché", fonts["pillK"], brMuted, 138, 248);
                g.DrawString("83% · 142k", fonts["pillV"], brMain, 138, 264);

                g.DrawString("Sesión total", fonts["pillK"], brMuted, 252, 248);
                g.DrawString("↓ 29k · ↑ 8.4k · 27p", fonts["pillVSm"], brMain, 252, 266);

                // Active agents header
                g.DrawString("Agentes activos", fonts["heroLbl"], brMuted, 34, 317);
                Rectangle cntPill = new Rectangle(342, 314, 28, 18);
                FillAndDrawRoundedRect(g, cntPill, 9, Color.FromArgb(30, 41, 59), Color.FromArgb(51, 65, 85), 1f);
                using (StringFormat sfCnt = new StringFormat())
                {
                    sfCnt.Alignment = StringAlignment.Center;
                    sfCnt.LineAlignment = StringAlignment.Center;
                    g.DrawString("3", fonts["pillK"], brMain, new RectangleF(cntPill.X, cntPill.Y, cntPill.Width, cntPill.Height), sfCnt);
                }

                // 3 mini agent rows
                string[] aNames = new string[] { "Reina", "Obrera", "Error" };
                string[] aModels = new string[] { "gemini-2.5", "sonnet-4", "flash-2" };
                string[] aTags = new string[] { "Girasol · Plan", "Campanilla · C#", "Reintentando" };
                Color[] aDots = new Color[] {
                    Color.FromArgb(250, 204, 21),
                    Color.FromArgb(59, 130, 246),
                    Color.FromArgb(239, 68, 68)
                };
                Color[] aNameCols = new Color[] { textMain, textMain, Color.FromArgb(252, 165, 165) };
                Color[] aTagBgs = new Color[] {
                    Color.FromArgb(46, 38, 14),
                    Color.FromArgb(20, 35, 58),
                    Color.FromArgb(52, 22, 24)
                };
                Color[] aTagFgs = new Color[] {
                    Color.FromArgb(253, 224, 71),
                    Color.FromArgb(147, 197, 253),
                    Color.FromArgb(252, 165, 165)
                };

                for (int i = 0; i < 3; i++)
                {
                    int ry = 338 + i * 36;
                    Rectangle rowRect = new Rectangle(34, ry, 336, 31);
                    FillAndDrawRoundedRect(g, rowRect, 9, tileBg, Color.FromArgb(31, 41, 55), 1f);
                    using (SolidBrush db = new SolidBrush(aDots[i]))
                    {
                        g.FillEllipse(db, 44, ry + 11, 9, 9);
                    }
                    using (SolidBrush nb = new SolidBrush(aNameCols[i]))
                    {
                        g.DrawString(aNames[i], fonts["agentName"], nb, 60, ry + 8);
                    }
                    g.DrawString(aModels[i], fonts["agentModel"], brDim, 114, ry + 9);

                    Rectangle tagRect = new Rectangle(246, ry + 6, 114, 19);
                    FillAndDrawRoundedRect(g, tagRect, 9, aTagBgs[i], Color.FromArgb(75, aTagFgs[i]), 0.8f);
                    using (StringFormat sfTag = new StringFormat())
                    {
                        sfTag.Alignment = StringAlignment.Center;
                        sfTag.LineAlignment = StringAlignment.Center;
                        using (SolidBrush tb = new SolidBrush(aTagFgs[i]))
                        {
                            g.DrawString(aTags[i], fonts["agentTag"], tb, new RectangleF(tagRect.X, tagRect.Y, tagRect.Width, tagRect.Height), sfTag);
                        }
                    }
                }

                // Footer divider + hint + pill button
                using (Pen divPen = new Pen(Color.FromArgb(30, 41, 59), 1f))
                {
                    g.DrawLine(divPen, 34, 454, 370, 454);
                }
                g.DrawString("Mantené apretada para minimizar", fonts["footHint"], brDim, 34, 470);
                Rectangle minBtn = new Rectangle(228, 465, 142, 28);
                FillAndDrawRoundedRect(g, minBtn, 14, Color.FromArgb(31, 41, 55), Color.FromArgb(55, 65, 81), 1f);
                using (StringFormat sfMin = new StringFormat())
                {
                    sfMin.Alignment = StringAlignment.Center;
                    sfMin.LineAlignment = StringAlignment.Center;
                    g.DrawString("Minimizar a pestaña", fonts["pillK"], brMain, new RectangleF(minBtn.X, minBtn.Y, minBtn.Width, minBtn.Height), sfMin);
                }
            }

            // Numbered callout badges 1..8 anchored cleanly outside text areas
            PaintCalloutNumberBadge(g, 18f, 24f, 10f, 1, badgeFill, cardBg, badgeText, fonts["callout"]);
            PaintCalloutNumberBadge(g, 18f, 96f, 10f, 2, badgeFill, cardBg, badgeText, fonts["callout"]);
            PaintCalloutNumberBadge(g, 385f, 96f, 10f, 3, badgeFill, cardBg, badgeText, fonts["callout"]);
            PaintCalloutNumberBadge(g, 18f, 211f, 10f, 4, badgeFill, cardBg, badgeText, fonts["callout"]);
            PaintCalloutNumberBadge(g, 77f, 296f, 10f, 5, badgeFill, cardBg, badgeText, fonts["callout"]);
            PaintCalloutNumberBadge(g, 181f, 296f, 10f, 6, badgeFill, cardBg, badgeText, fonts["callout"]);
            PaintCalloutNumberBadge(g, 306f, 296f, 10f, 7, badgeFill, cardBg, badgeText, fonts["callout"]);
            PaintCalloutNumberBadge(g, 385f, 353f, 10f, 8, badgeFill, cardBg, badgeText, fonts["callout"]);
        }

        private void ShowHiveInfoGuideDialog()
        {
            Bitmap hiveBmp = null;
            Dictionary<string, Font> fonts = new Dictionary<string, Font>();
            try
            {
                hiveBmp = RenderHiveSkepBitmap();
                fonts["proj"] = new Font("Segoe UI", 7.5f, FontStyle.Bold);
                fonts["title"] = new Font("Segoe UI", 11.2f, FontStyle.Bold);
                fonts["meta"] = new Font("Segoe UI", 7.3f, FontStyle.Regular);
                fonts["close"] = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                fonts["heroLbl"] = new Font("Segoe UI", 7.4f, FontStyle.Bold);
                fonts["heroLblSm"] = new Font("Segoe UI", 6.8f, FontStyle.Bold);
                fonts["heroVal"] = new Font("Segoe UI", 13.5f, FontStyle.Bold);
                fonts["heroSub"] = new Font("Segoe UI", 6.8f, FontStyle.Regular);
                fonts["banner"] = new Font("Segoe UI", 7.4f, FontStyle.Bold);
                fonts["pillK"] = new Font("Segoe UI", 7.0f, FontStyle.Bold);
                fonts["pillV"] = new Font("Segoe UI", 8.2f, FontStyle.Bold);
                fonts["pillVSm"] = new Font("Segoe UI", 6.6f, FontStyle.Bold);
                fonts["agentName"] = new Font("Segoe UI", 7.8f, FontStyle.Bold);
                fonts["agentModel"] = new Font("Segoe UI", 6.9f, FontStyle.Regular);
                fonts["agentTag"] = new Font("Segoe UI", 6.7f, FontStyle.Bold);
                fonts["footHint"] = new Font("Segoe UI", 6.8f, FontStyle.Regular);
                fonts["badgeBold"] = new Font("Segoe UI", 8.2f, FontStyle.Bold);
                fonts["badgeSm"] = new Font("Segoe UI", 7.2f, FontStyle.Bold);
                fonts["callout"] = new Font("Segoe UI", 7.8f, FontStyle.Bold);

                using (Form dlg = new Form())
            {
                dlg.Text = "Guía de la Colmena — PCMonitor";
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.Size = new Size(980, 668);
                dlg.MinimumSize = new Size(760, 520);
                dlg.BackColor = Palette.Bg;
                dlg.ForeColor = Palette.Text;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.KeyPreview = true;
                dlg.Font = BodyFont;
                dlg.HandleCreated += delegate { ThemeHelper.ApplyDarkTitleBar(dlg.Handle); };
                dlg.Load += delegate { ThemeHelper.ApplyDarkTitleBar(dlg.Handle); };
                dlg.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Escape)
                    {
                        dlg.Close();
                    }
                };

                // Header bar
                Panel header = new Panel();
                header.Dock = DockStyle.Top;
                header.Height = 66;
                header.BackColor = Palette.Bg;
                dlg.Controls.Add(header);

                Label hTitle = new Label();
                hTitle.Text = "Guía visual de la Colmena";
                hTitle.Font = TitleFont;
                hTitle.ForeColor = Palette.Text;
                hTitle.BackColor = Palette.Bg;
                hTitle.Location = new Point(22, 12);
                hTitle.AutoSize = true;
                header.Controls.Add(hTitle);

                Label hSub = new Label();
                hSub.Text = "Qué significa cada valor, insignia de alerta y gesto en la ventana móvil de la colmena.";
                hSub.Font = MetaFont;
                hSub.ForeColor = Palette.Muted;
                hSub.BackColor = Palette.Bg;
                hSub.Location = new Point(22, 38);
                hSub.AutoSize = true;
                header.Controls.Add(hSub);

                Panel headerDiv = new Panel();
                headerDiv.Dock = DockStyle.Bottom;
                headerDiv.Height = 1;
                headerDiv.BackColor = Palette.Border;
                header.Controls.Add(headerDiv);

                // Footer bar
                Panel footer = new Panel();
                footer.Dock = DockStyle.Bottom;
                footer.Height = 54;
                footer.BackColor = Palette.Bg;
                dlg.Controls.Add(footer);

                Panel footerDiv = new Panel();
                footerDiv.Dock = DockStyle.Top;
                footerDiv.Height = 1;
                footerDiv.BackColor = Palette.Border;
                footer.Controls.Add(footerDiv);

                Label fNote = new Label();
                fNote.Text = "Los valores mostrados en la captura de ejemplo son ilustrativos.";
                fNote.Font = MetaFont;
                fNote.ForeColor = Palette.Muted;
                fNote.BackColor = Palette.Bg;
                fNote.Location = new Point(22, 19);
                fNote.AutoSize = true;
                footer.Controls.Add(fNote);

                FlatButton closeBtn = new FlatButton();
                closeBtn.Text = "Cerrar";
                closeBtn.Variant = "secondary";
                closeBtn.Font = BodyBoldFont;
                closeBtn.Size = new Size(104, 32);
                closeBtn.ApplyPalette(Palette);
                closeBtn.Click += delegate { dlg.Close(); };
                footer.Controls.Add(closeBtn);
                footer.Resize += delegate
                {
                    closeBtn.Location = new Point(footer.ClientSize.Width - closeBtn.Width - 22, 12);
                };
                closeBtn.Location = new Point(dlg.ClientSize.Width - closeBtn.Width - 22, 12);

                // Scrollable body
                Panel body = new Panel();
                body.Dock = DockStyle.Fill;
                body.AutoScroll = true;
                body.BackColor = Palette.Bg;
                dlg.Controls.Add(body);
                body.BringToFront();

                // Left: GDI+ mockup of #hiveInfoModal
                DoubleBufferedCanvas mockup = new DoubleBufferedCanvas();
                mockup.Size = new Size(404, 524);
                mockup.BackColor = Palette.Bg;
                mockup.Paint += delegate(object sender, PaintEventArgs e)
                {
                    PaintHiveInfoMockup(e.Graphics, mockup.ClientSize, hiveBmp, fonts);
                };
                body.Controls.Add(mockup);

                // Right: Numbered legend card
                HiveGuideLegendItem[] items = new HiveGuideLegendItem[]
                {
                    new HiveGuideLegendItem(1, "Proyecto y estado", "Nombre del proyecto (lo único que se ve bajo la colmena), título de la tarea, modo (Reina o enjambre) y duración de la ronda actual."),
                    new HiveGuideLegendItem(2, "Contexto actual (ctx)", "Tamaño del último paso (input + cache_read). Indica qué tan llena está la ventana del modelo."),
                    new HiveGuideLegendItem(3, "Ronda actual (sin caché)", "Tokens reales (input + output) consumidos desde tu último mensaje, más pasos ejecutados."),
                    new HiveGuideLegendItem(4, "Banner de recomendación", "Aparece cuando el contexto crece y te avisa si conviene usar /compact o abrir una nueva conversación."),
                    new HiveGuideLegendItem(5, "Cuota IA", "Muestra OK o el porcentaje restante y hora local de reinicio cuando se detecta cuota baja."),
                    new HiveGuideLegendItem(6, "Caché", "Porcentaje y volumen leído de caché (historial reutilizado, mucho más liviano para cuota)."),
                    new HiveGuideLegendItem(7, "Sesión total", "Acumulado histórico de entrada nueva, salida y pasos de toda la conversación (incluyendo swarms previos)."),
                    new HiveGuideLegendItem(8, "Agentes activos", "Lista en vivo con color, apodo/nombre, modelo, flor/estado y tarea de cada abeja.")
                };

                CardPanel legendCard = new CardPanel();
                legendCard.CornerRadius = Palette.CardRadius;
                legendCard.BorderThickness = 1;
                legendCard.BackColor = Palette.Card;
                legendCard.FillColor = Palette.Card;
                legendCard.BorderColor = Palette.Border;
                body.Controls.Add(legendCard);

                Label legendTitle = new Label();
                legendTitle.Text = "Qué muestra cada sección";
                legendTitle.Font = BodyBoldFont;
                legendTitle.ForeColor = Palette.Text;
                legendTitle.BackColor = Palette.Card;
                legendTitle.AutoSize = true;
                legendCard.Controls.Add(legendTitle);

                List<Panel> numBadges = new List<Panel>();
                List<Label> itemTitles = new List<Label>();
                List<Label> itemDescs = new List<Label>();

                for (int i = 0; i < items.Length; i++)
                {
                    HiveGuideLegendItem it = items[i];
                    Panel bdg = new DoubleBufferedCanvas();
                    bdg.Size = new Size(20, 20);
                    bdg.BackColor = Palette.Card;
                    int numCopy = it.Number;
                    bdg.Paint += delegate(object sender, PaintEventArgs e)
                    {
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                        PaintCalloutNumberBadge(
                            e.Graphics,
                            10f,
                            10f,
                            9f,
                            numCopy,
                            Color.FromArgb(245, 158, 11),
                            Palette.Card,
                            Color.FromArgb(15, 12, 6),
                            fonts["callout"]
                        );
                    };
                    legendCard.Controls.Add(bdg);
                    numBadges.Add(bdg);

                    Label tLbl = new Label();
                    tLbl.Text = it.Title;
                    tLbl.Font = MetaBoldFont;
                    tLbl.ForeColor = Palette.Text;
                    tLbl.BackColor = Palette.Card;
                    tLbl.AutoSize = false;
                    legendCard.Controls.Add(tLbl);
                    itemTitles.Add(tLbl);

                    Label dLbl = new Label();
                    dLbl.Text = it.Description;
                    dLbl.Font = MetaFont;
                    dLbl.ForeColor = Palette.Muted;
                    dLbl.BackColor = Palette.Card;
                    dLbl.AutoSize = false;
                    legendCard.Controls.Add(dLbl);
                    itemDescs.Add(dLbl);
                }

                // Bottom compact Alerts & Gestures box
                CardPanel notesCard = new CardPanel();
                notesCard.CornerRadius = Palette.ControlRadius;
                notesCard.BorderThickness = 1;
                notesCard.BackColor = Palette.Elevated;
                notesCard.FillColor = Palette.Elevated;
                notesCard.BorderColor = Palette.Border;
                body.Controls.Add(notesCard);

                Panel warnBadge = new DoubleBufferedCanvas();
                warnBadge.Size = new Size(18, 18);
                warnBadge.BackColor = Palette.Elevated;
                warnBadge.Paint += delegate(object sender, PaintEventArgs e)
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    PaintAlertExclamationBadge(
                        e.Graphics,
                        new RectangleF(1f, 1f, 16f, 16f),
                        Color.FromArgb(250, 204, 21),
                        Palette.Elevated,
                        Color.FromArgb(24, 16, 4),
                        fonts["badgeBold"]
                    );
                };
                notesCard.Controls.Add(warnBadge);

                Label warnLbl = new Label();
                warnLbl.Text = "Alerta amarilla: >= 300k ctx, conviene /compact pronto.";
                warnLbl.Font = MetaFont;
                warnLbl.ForeColor = Palette.Text;
                warnLbl.BackColor = Palette.Elevated;
                warnLbl.AutoSize = false;
                notesCard.Controls.Add(warnLbl);

                Panel critBadge = new DoubleBufferedCanvas();
                critBadge.Size = new Size(18, 18);
                critBadge.BackColor = Palette.Elevated;
                critBadge.Paint += delegate(object sender, PaintEventArgs e)
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    PaintAlertExclamationBadge(
                        e.Graphics,
                        new RectangleF(1f, 1f, 16f, 16f),
                        Color.FromArgb(239, 68, 68),
                        Palette.Elevated,
                        Color.FromArgb(255, 245, 245),
                        fonts["badgeBold"]
                    );
                };
                notesCard.Controls.Add(critBadge);

                Label critLbl = new Label();
                critLbl.Text = "Alerta roja: >= 550k ctx o muy larga, urgente /compact o nueva conversación.";
                critLbl.Font = MetaFont;
                critLbl.ForeColor = Palette.Text;
                critLbl.BackColor = Palette.Elevated;
                critLbl.AutoSize = false;
                notesCard.Controls.Add(critLbl);

                Panel notesDiv = new Panel();
                notesDiv.Height = 1;
                notesDiv.BackColor = Palette.Border;
                notesCard.Controls.Add(notesDiv);

                Label gesturesLbl = new Label();
                gesturesLbl.Text = "Gestos: Toque en la colmena: abre esta ventana · Mantener apretada: minimiza a la pestaña.";
                gesturesLbl.Font = MetaFont;
                gesturesLbl.ForeColor = Palette.Muted;
                gesturesLbl.BackColor = Palette.Elevated;
                gesturesLbl.AutoSize = false;
                notesCard.Controls.Add(gesturesLbl);

                Panel bottomSpacer = new Panel();
                bottomSpacer.BackColor = Palette.Bg;
                body.Controls.Add(bottomSpacer);

                Action layoutGuide = delegate
                {
                    int vw = body.ClientSize.Width;
                    bool sideBySide = vw >= 820;
                    int marginX = 20;
                    int marginY = 14;
                    int gap = 18;

                    int rightX;
                    int rightY;
                    int rightW;

                    if (sideBySide)
                    {
                        mockup.Location = new Point(marginX, marginY);
                        rightX = marginX + mockup.Width + gap;
                        rightY = marginY;
                        rightW = Math.Max(300, vw - rightX - marginX);
                    }
                    else
                    {
                        int mockX = Math.Max(marginX, (vw - mockup.Width) / 2);
                        mockup.Location = new Point(mockX, marginY);
                        rightX = marginX;
                        rightY = marginY + mockup.Height + 14;
                        rightW = Math.Max(300, vw - marginX * 2);
                    }

                    // Legend card layout
                    legendTitle.Location = new Point(16, 12);
                    int ly = 36;
                    int textX = 44;
                    int textW = Math.Max(140, rightW - textX - 16);
                    for (int i = 0; i < items.Length; i++)
                    {
                        numBadges[i].Location = new Point(16, ly + 1);
                        itemTitles[i].SetBounds(textX, ly, textW, 16);
                        int dH = MeasureWrappedHeight(items[i].Description, MetaFont, textW);
                        itemDescs[i].SetBounds(textX, ly + 16, textW, dH);
                        ly += 16 + dH + 8;
                    }
                    int legendH = ly + 6;
                    legendCard.SetBounds(rightX, rightY, rightW, legendH);

                    // Alerts & Gestures box
                    int ny = rightY + legendH + 12;
                    int nTextX = 40;
                    int nTextW = Math.Max(140, rightW - nTextX - 14);
                    int wH = MeasureWrappedHeight(warnLbl.Text, MetaFont, nTextW);
                    int cH = MeasureWrappedHeight(critLbl.Text, MetaFont, nTextW);
                    int gH = MeasureWrappedHeight(gesturesLbl.Text, MetaFont, Math.Max(160, rightW - 28));

                    int cy = 12;
                    warnBadge.Location = new Point(14, cy);
                    warnLbl.SetBounds(nTextX, cy + 1, nTextW, Math.Max(18, wH));
                    cy += Math.Max(20, wH + 2) + 6;

                    critBadge.Location = new Point(14, cy);
                    critLbl.SetBounds(nTextX, cy + 1, nTextW, Math.Max(18, cH));
                    cy += Math.Max(20, cH + 2) + 9;

                    notesDiv.SetBounds(14, cy, Math.Max(80, rightW - 28), 1);
                    cy += 9;

                    gesturesLbl.SetBounds(14, cy, Math.Max(160, rightW - 28), gH);
                    int notesH = cy + gH + 12;
                    notesCard.SetBounds(rightX, ny, rightW, notesH);

                    int totalBottom = Math.Max(mockup.Bottom, notesCard.Bottom) + 16;
                    bottomSpacer.SetBounds(0, totalBottom, 1, 8);
                };

                body.Resize += delegate { layoutGuide(); };
                dlg.Load += delegate
                {
                    layoutGuide();
                    closeBtn.Location = new Point(footer.ClientSize.Width - closeBtn.Width - 22, 12);
                };
                layoutGuide();
                dlg.ShowDialog(this);
                }
            }
            finally
            {
                if (hiveBmp != null)
                {
                    try { hiveBmp.Dispose(); } catch { }
                }
                foreach (KeyValuePair<string, Font> kv in fonts)
                {
                    if (kv.Value != null)
                    {
                        try { kv.Value.Dispose(); } catch { }
                    }
                }
                fonts.Clear();
            }
        }

        private void ShowFlowersCatalogDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Catálogo de las 10 flores — PCMonitor";
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.Size = new Size(860, 620);
                dlg.MinimumSize = new Size(640, 460);
                dlg.BackColor = Palette.Bg;
                dlg.ForeColor = Palette.Text;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.KeyPreview = true;
                dlg.Font = BodyFont;
                dlg.HandleCreated += delegate { ThemeHelper.ApplyDarkTitleBar(dlg.Handle); };
                dlg.Load += delegate { ThemeHelper.ApplyDarkTitleBar(dlg.Handle); };
                dlg.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Escape)
                    {
                        dlg.Close();
                    }
                };

                // Header
                Panel header = new Panel();
                header.Dock = DockStyle.Top;
                header.Height = 66;
                header.BackColor = Palette.Bg;
                dlg.Controls.Add(header);

                Label hTitle = new Label();
                hTitle.Text = "Muestrario de Flores (10 tipos)";
                hTitle.Font = TitleFont;
                hTitle.ForeColor = Palette.Text;
                hTitle.BackColor = Palette.Bg;
                hTitle.Location = new Point(22, 12);
                hTitle.AutoSize = true;
                header.Controls.Add(hTitle);

                Label hSub = new Label();
                hSub.Text = "Cada tipo de tarea que realiza un agente hace florecer una especie distinta en el jardín.";
                hSub.Font = MetaFont;
                hSub.ForeColor = Palette.Muted;
                hSub.BackColor = Palette.Bg;
                hSub.Location = new Point(22, 38);
                hSub.AutoSize = true;
                header.Controls.Add(hSub);

                Panel headerDiv = new Panel();
                headerDiv.Dock = DockStyle.Bottom;
                headerDiv.Height = 1;
                headerDiv.BackColor = Palette.Border;
                header.Controls.Add(headerDiv);

                // Footer
                Panel footer = new Panel();
                footer.Dock = DockStyle.Bottom;
                footer.Height = 54;
                footer.BackColor = Palette.Bg;
                dlg.Controls.Add(footer);

                Panel footerDiv = new Panel();
                footerDiv.Dock = DockStyle.Top;
                footerDiv.Height = 1;
                footerDiv.BackColor = Palette.Border;
                footer.Controls.Add(footerDiv);

                Label fNote = new Label();
                fNote.Text = "Incluye la flor cósmica especial para tareas secretas o sin categoría propia.";
                fNote.Font = MetaFont;
                fNote.ForeColor = Palette.Muted;
                fNote.BackColor = Palette.Bg;
                fNote.Location = new Point(22, 19);
                fNote.AutoSize = true;
                footer.Controls.Add(fNote);

                FlatButton closeBtn = new FlatButton();
                closeBtn.Text = "Cerrar";
                closeBtn.Variant = "secondary";
                closeBtn.Font = BodyBoldFont;
                closeBtn.Size = new Size(104, 32);
                closeBtn.ApplyPalette(Palette);
                closeBtn.Click += delegate { dlg.Close(); };
                footer.Controls.Add(closeBtn);
                footer.Resize += delegate
                {
                    closeBtn.Location = new Point(footer.ClientSize.Width - closeBtn.Width - 22, 12);
                };

                // Scrollable 2x5 flower grid
                Panel scroll = new Panel();
                scroll.Dock = DockStyle.Fill;
                scroll.AutoScroll = true;
                scroll.BackColor = Palette.Bg;
                dlg.Controls.Add(scroll);
                scroll.BringToFront();

                List<CardPanel> cards = new List<CardPanel>();
                List<Panel> bars = new List<Panel>();
                List<CardPanel> spriteHosts = new List<CardPanel>();
                List<Panel> spriteCanvases = new List<Panel>();
                List<Label> titleLbls = new List<Label>();
                List<Label> botLbls = new List<Label>();
                List<Label> descLbls = new List<Label>();

                for (int i = 0; i < AgentFlowerSpecs.Count; i++)
                {
                    AgentFlowerSpec spec = AgentFlowerSpecs[i];

                    CardPanel card = new CardPanel();
                    card.CornerRadius = Palette.ControlRadius;
                    card.BorderThickness = 1;
                    card.BackColor = Palette.Elevated;
                    card.FillColor = Palette.Elevated;
                    card.BorderColor = Palette.Border;
                    scroll.Controls.Add(card);
                    cards.Add(card);

                    Panel accentBar = new Panel();
                    accentBar.BackColor = spec.AccentColor;
                    card.Controls.Add(accentBar);
                    bars.Add(accentBar);

                    CardPanel spriteHost = new CardPanel();
                    spriteHost.CornerRadius = Math.Max(6, Palette.ControlRadius);
                    spriteHost.BorderThickness = 1;
                    spriteHost.BackColor = Palette.Input;
                    spriteHost.FillColor = Palette.Input;
                    spriteHost.BorderColor = Color.FromArgb(72, spec.AccentColor);
                    card.Controls.Add(spriteHost);
                    spriteHosts.Add(spriteHost);

                    Panel spriteCanvas = new DoubleBufferedCanvas();
                    spriteCanvas.BackColor = Palette.Input;
                    spriteCanvas.Size = new Size(44, 48);
                    Bitmap bmpRef = spec.Sprite;
                    spriteCanvas.Paint += delegate(object sender, PaintEventArgs e)
                    {
                        if (bmpRef == null) return;
                        Graphics g = e.Graphics;
                        InterpolationMode prevInterp = g.InterpolationMode;
                        PixelOffsetMode prevOffset = g.PixelOffsetMode;
                        SmoothingMode prevSmooth = g.SmoothingMode;
                        try
                        {
                            g.InterpolationMode = InterpolationMode.NearestNeighbor;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            g.SmoothingMode = SmoothingMode.None;
                            g.DrawImage(bmpRef, new Rectangle(0, 0, 44, 48));
                        }
                        finally
                        {
                            g.InterpolationMode = prevInterp;
                            g.PixelOffsetMode = prevOffset;
                            g.SmoothingMode = prevSmooth;
                        }
                    };
                    spriteHost.Controls.Add(spriteCanvas);
                    spriteCanvases.Add(spriteCanvas);

                    Label titleLbl = new Label();
                    titleLbl.Text = spec.Title;
                    titleLbl.Font = BodyBoldFont;
                    titleLbl.ForeColor = Palette.Text;
                    titleLbl.BackColor = Palette.Elevated;
                    titleLbl.AutoSize = false;
                    card.Controls.Add(titleLbl);
                    titleLbls.Add(titleLbl);

                    Label botLbl = new Label();
                    botLbl.Text = spec.Botanical;
                    botLbl.Font = MetaBoldFont;
                    botLbl.ForeColor = spec.AccentColor;
                    botLbl.BackColor = Palette.Elevated;
                    botLbl.AutoSize = false;
                    card.Controls.Add(botLbl);
                    botLbls.Add(botLbl);

                    Label descLbl = new Label();
                    descLbl.Text = spec.Description;
                    descLbl.Font = MetaFont;
                    descLbl.ForeColor = Palette.Muted;
                    descLbl.BackColor = Palette.Elevated;
                    descLbl.AutoSize = false;
                    card.Controls.Add(descLbl);
                    descLbls.Add(descLbl);
                }

                Panel bottomSpacer = new Panel();
                bottomSpacer.BackColor = Palette.Bg;
                scroll.Controls.Add(bottomSpacer);

                Action layoutGrid = delegate
                {
                    int padX = 22;
                    int padY = 16;
                    int availW = scroll.ClientSize.Width - padX * 2;
                    int fGapX = 12;
                    int fGapY = 10;
                    int cols = availW >= 540 ? 2 : 1;
                    int tileW = Math.Max(240, (availW - (cols - 1) * fGapX) / cols);
                    int tileH = 82;

                    for (int i = 0; i < cards.Count; i++)
                    {
                        int col = i % cols;
                        int row = i / cols;
                        int tx = padX + col * (tileW + fGapX);
                        int ty = padY + row * (tileH + fGapY);
                        cards[i].SetBounds(tx, ty, tileW, tileH);
                        bars[i].SetBounds(1, 1, 3, tileH - 2);

                        int hostW = 56;
                        int hostH = 58;
                        spriteHosts[i].SetBounds(12, (tileH - hostH) / 2, hostW, hostH);
                        spriteCanvases[i].SetBounds((hostW - 44) / 2, (hostH - 48) / 2, 44, 48);

                        int textX = 78;
                        int textW = Math.Max(90, tileW - textX - 12);
                        titleLbls[i].SetBounds(textX, 11, textW, 19);
                        botLbls[i].SetBounds(textX, 30, textW, 16);
                        descLbls[i].SetBounds(textX, 47, textW, 28);
                    }

                    int rows = (cards.Count + cols - 1) / cols;
                    int bottomY = padY + rows * tileH + Math.Max(0, rows - 1) * fGapY + 12;
                    bottomSpacer.SetBounds(0, bottomY, 1, 10);
                };

                scroll.Resize += delegate { layoutGrid(); };
                dlg.Load += delegate
                {
                    layoutGrid();
                    closeBtn.Location = new Point(footer.ClientSize.Width - closeBtn.Width - 22, 12);
                };

                layoutGrid();
                dlg.ShowDialog(this);
            }
        }

        private static Bitmap RenderAgentFlowerBitmap(string kind)
        {
            PixelGridPainter p = new PixelGridPainter(22, 24);
            string stDark = "#15803D";
            string stMid = "#22C55E";
            string stHi = "#4ADE80";
            string outlineCol = "#141118";

            if (kind == "rose")
            {
                p.Rect(10, 12, 2, 10, stMid);
                p.Rect(10, 12, 1, 10, stHi);
                p.Set(11, 15, stDark);
                p.Set(9, 17, "#BE185D");
                p.Pts(new int[] { 6,16, 7,16, 8,16, 7,17, 8,17, 9,17 }, stDark);
                p.Pts(new int[] { 7,16, 8,16, 8,17 }, stMid);
                p.Pts(new int[] { 12,18, 13,18, 14,18, 15,17, 13,19, 14,19 }, stDark);
                p.Pts(new int[] { 12,18, 13,18, 14,18 }, stMid);
                p.Pts(new int[] { 7,11, 8,12, 9,12, 12,12, 13,12, 14,11 }, stDark);
                p.Rect(6, 5, 10, 6, "#BE185D");
                p.Rect(7, 4, 8, 8, "#DB2777");
                p.Rect(8, 3, 6, 9, "#DB2777");
                p.Pts(new int[] { 7,4, 8,4, 9,4, 12,4, 13,4, 6,6, 6,7, 15,6, 15,7, 8,11, 13,11 }, "#EC4899");
                p.Pts(new int[] { 7,5, 8,5, 13,5, 14,5, 8,7, 9,7, 12,7, 13,7, 9,9, 10,9, 11,9, 12,9 }, "#F472B6");
                p.Pts(new int[] { 8,3, 9,3, 12,3, 10,5, 11,5, 9,6, 12,6, 10,7, 11,7, 10,8 }, "#FBCFE8");
                p.Set(10, 6, "#9D174D");
                p.Set(11, 6, "#BE185D");
                outlineCol = "#280D1C";
            }
            else if (kind == "bluebell")
            {
                p.Pts(new int[] { 11,22, 11,21, 11,20, 11,19, 11,18, 11,17, 11,16, 11,15, 11,14, 11,13, 11,12 }, stMid);
                p.Pts(new int[] { 10,12, 10,11, 10,10, 10,9, 10,8, 10,7, 10,6, 10,5 }, stMid);
                p.Pts(new int[] { 9,5, 8,4, 7,4, 6,5, 6,6 }, stHi);
                p.Pts(new int[] { 12,21, 13,20, 14,18, 15,16, 15,15, 14,19, 13,21 }, stDark);
                p.Pts(new int[] { 13,20, 14,18, 15,16 }, stMid);
                p.Pts(new int[] { 10,21, 9,19, 8,17, 7,16, 8,18, 9,20 }, stDark);
                p.Pts(new int[] { 9,19, 8,17 }, stMid);
                p.Pts(new int[] { 5,7, 6,7, 7,7, 8,7, 6,6, 7,6 }, stDark);
                p.Set(6, 6, stHi);
                p.Rect(5, 8, 4, 2, "#1D4ED8");
                p.Rect(4, 10, 6, 3, "#2563EB");
                p.Rect(3, 13, 8, 2, "#3B82F6");
                p.Pts(new int[] { 2,15, 3,15, 5,15, 6,15, 8,15, 9,15, 11,15 }, "#60A5FA");
                p.Pts(new int[] { 3,15, 6,15, 9,15 }, "#BFDBFE");
                p.Pts(new int[] { 5,8, 5,9, 5,10, 4,11, 4,12, 4,13 }, "#60A5FA");
                p.Pts(new int[] { 5,10, 5,11, 5,12 }, "#93C5FD");
                p.Pts(new int[] { 4,14, 5,14, 8,14, 9,14 }, "#1E3A8A");
                p.Set(6, 16, "#FDE047");
                p.Set(7, 16, "#FBBF24");
                outlineCol = "#0F172A";
            }
            else if (kind == "lotus")
            {
                p.Rect(4, 17, 14, 3, "#065F46");
                p.Rect(6, 16, 10, 5, "#047857");
                p.Pts(new int[] { 5,17, 6,17, 7,17, 8,17, 13,17, 14,17, 15,17 }, "#10B981");
                p.Pts(new int[] { 10,20, 11,20, 10,21, 11,21 }, stDark);
                p.Pts(new int[] { 2,12, 3,12, 4,12, 3,13, 4,13, 5,13, 4,14, 5,14, 6,14, 5,15, 6,15, 7,15 }, "#059669");
                p.Pts(new int[] { 19,12, 18,12, 17,12, 18,13, 17,13, 16,13, 17,14, 16,14, 15,14, 16,15, 15,15, 14,15 }, "#059669");
                p.Pts(new int[] { 3,12, 4,13, 5,14, 18,12, 17,13, 16,14 }, "#34D399");
                p.Pts(new int[] { 4,8, 5,8, 5,9, 6,9, 6,10, 7,10, 7,11, 8,11, 6,12, 7,12, 8,12, 8,13, 9,13 }, "#10B981");
                p.Pts(new int[] { 17,8, 16,8, 16,9, 15,9, 15,10, 14,10, 14,11, 13,11, 15,12, 14,12, 13,12, 13,13, 12,13 }, "#10B981");
                p.Pts(new int[] { 5,8, 5,9, 6,10, 7,11, 16,8, 16,9, 15,10, 14,11 }, "#6EE7B7");
                p.Pts(new int[] { 10,4, 11,4, 9,5, 10,5, 11,5, 12,5, 8,6, 9,6, 10,6, 11,6, 12,6, 13,6, 8,7, 9,7, 10,7, 11,7, 12,7, 13,7 }, "#34D399");
                p.Rect(8, 8, 6, 7, "#10B981");
                p.Rect(9, 6, 4, 6, "#6EE7B7");
                p.Pts(new int[] { 10,4, 11,4, 10,5, 11,5, 10,6, 11,6, 10,7 }, "#D1FAE5");
                p.Rect(9, 13, 4, 2, "#F59E0B");
                p.Rect(10, 12, 2, 2, "#FDE047");
                p.Set(10, 14, "#FEF08A");
                p.Set(11, 14, "#FCD34D");
                outlineCol = "#062019";
            }
            else if (kind == "daisy")
            {
                p.Rect(10, 13, 2, 9, stMid);
                p.Rect(10, 13, 1, 9, stHi);
                p.Pts(new int[] { 6,17, 7,17, 8,17, 9,18, 7,18, 8,18 }, stDark);
                p.Pts(new int[] { 7,17, 8,17 }, stMid);
                p.Pts(new int[] { 12,19, 13,18, 14,18, 15,18, 13,19, 14,19 }, stDark);
                p.Pts(new int[] { 13,18, 14,18 }, stMid);
                string limeMid = "#A3E635";
                string limeHi = "#D9F99D";
                string limeTip = "#F7FEE7";
                p.Rect(10, 2, 2, 4, limeHi);
                p.Rect(10, 2, 2, 1, limeTip);
                p.Rect(10, 11, 2, 4, limeMid);
                p.Rect(4, 7, 4, 3, limeHi);
                p.Rect(4, 8, 1, 1, limeTip);
                p.Rect(14, 7, 4, 3, limeMid);
                p.Set(17, 8, limeHi);
                p.Pts(new int[] { 5,3, 6,3, 6,4, 7,4, 7,5, 8,5, 5,4, 6,5 }, limeHi);
                p.Set(5, 3, limeTip);
                p.Pts(new int[] { 15,3, 16,3, 15,4, 14,4, 14,5, 13,5, 16,4, 15,5 }, limeMid);
                p.Set(15, 3, limeHi);
                p.Pts(new int[] { 5,12, 6,12, 6,11, 7,11, 7,10, 8,10, 5,11, 6,10 }, limeMid);
                p.Pts(new int[] { 15,12, 16,12, 15,11, 14,11, 14,10, 13,10, 16,11, 15,10 }, "#84CC16");
                p.Rect(8, 6, 6, 5, "#D97706");
                p.Rect(9, 6, 4, 4, "#F59E0B");
                p.Rect(9, 7, 3, 2, "#FDE047");
                p.Set(10, 7, "#FEF9C3");
                outlineCol = "#18240B";
            }
            else if (kind == "forgetmenot")
            {
                p.Pts(new int[] { 11,22, 11,21, 11,20, 11,19, 11,18, 11,17, 11,16, 11,15, 11,14, 11,13, 11,12 }, stMid);
                p.Pts(new int[] { 10,15, 9,14, 8,13, 7,12 }, stMid);
                p.Pts(new int[] { 12,14, 13,13, 14,12, 15,11 }, stMid);
                p.Pts(new int[] { 11,11, 11,10, 11,9 }, stHi);
                p.Pts(new int[] { 8,19, 9,19, 10,20, 9,20 }, stDark);
                p.Pts(new int[] { 12,19, 13,18, 14,18, 13,19 }, stDark);
                DrawMiniSkyBlossom(p, 11, 6);
                DrawMiniSkyBlossom(p, 6, 10);
                DrawMiniSkyBlossom(p, 16, 9);
                outlineCol = "#0C1A2A";
            }
            else if (kind == "tulip")
            {
                p.Rect(10, 12, 2, 10, stMid);
                p.Rect(10, 12, 1, 10, stHi);
                p.Pts(new int[] { 9,21, 8,20, 7,19, 6,17, 5,15, 5,13, 6,14, 7,16, 8,18, 9,19 }, stDark);
                p.Pts(new int[] { 6,17, 5,15, 5,13, 6,14, 7,16 }, stMid);
                p.Pts(new int[] { 12,21, 13,20, 14,19, 15,17, 16,15, 16,13, 15,14, 14,16, 13,18, 12,19 }, stDark);
                p.Pts(new int[] { 15,17, 16,15, 16,13, 15,14, 14,16 }, stMid);
                p.Rect(7, 7, 8, 5, "#EA580C");
                p.Rect(8, 12, 6, 1, "#C2410C");
                p.Rect(6, 5, 10, 3, "#EA580C");
                p.Pts(new int[] { 6,4, 7,3, 7,4, 7,5 }, "#FB923C");
                p.Pts(new int[] { 10,2, 11,2, 9,3, 10,3, 11,3, 12,3, 10,4, 11,4 }, "#FB923C");
                p.Pts(new int[] { 14,3, 15,4, 14,4, 14,5 }, "#F97316");
                p.Pts(new int[] { 7,5, 7,6, 7,7, 7,8, 7,9, 8,10, 8,11 }, "#FB923C");
                p.Pts(new int[] { 8,4, 8,5, 8,6, 8,7, 8,8, 9,6, 9,7 }, "#FDBA74");
                p.Pts(new int[] { 10,2, 10,3, 11,3, 9,4 }, "#FFEDD5");
                p.Pts(new int[] { 13,6, 13,7, 13,8, 13,9, 13,10, 14,7, 14,8, 14,9 }, "#C2410C");
                p.Set(11, 6, "#FDBA74");
                p.Set(11, 7, "#FB923C");
                outlineCol = "#2A1205";
            }
            else if (kind == "lavender")
            {
                p.Rect(10, 7, 2, 15, stDark);
                p.Rect(10, 12, 1, 10, stMid);
                p.Pts(new int[] { 9,21, 8,20, 7,18, 6,16, 7,19, 8,21 }, stDark);
                p.Pts(new int[] { 8,20, 7,18 }, stMid);
                p.Pts(new int[] { 12,21, 13,20, 14,18, 15,16, 14,19, 13,21 }, stDark);
                p.Pts(new int[] { 13,20, 14,18 }, stMid);
                int[] ys = new int[] { 14, 11, 8, 5 };
                int[] x0s = new int[] { 6, 7, 7, 8 };
                int[] x1s = new int[] { 15, 14, 14, 13 };
                string[] colLs = new string[] { "#A78BFA", "#C4B5FD", "#C4B5FD", "#DDD6FE" };
                string[] colRs = new string[] { "#6D28D9", "#7C3AED", "#7C3AED", "#8B5CF6" };
                for (int ti = 0; ti < ys.Length; ti++)
                {
                    p.Rect(x0s[ti], ys[ti], 3, 2, colLs[ti]);
                    p.Set(x0s[ti], ys[ti], "#EDE9FE");
                    p.Rect(x1s[ti] - 2, ys[ti], 3, 2, colRs[ti]);
                    p.Set(x1s[ti] - 2, ys[ti], "#A78BFA");
                    p.Rect(10, ys[ti] + 1, 2, 1, "#5B21B6");
                }
                p.Rect(9, 3, 4, 2, "#A78BFA");
                p.Rect(10, 2, 2, 1, "#EDE9FE");
                p.Set(10, 3, "#DDD6FE");
                outlineCol = "#1D0F38";
            }
            else if (kind == "orchid")
            {
                p.Rect(10, 14, 2, 8, stMid);
                p.Rect(10, 14, 1, 8, stHi);
                p.Pts(new int[] { 6,20, 7,20, 8,20, 9,21, 7,21, 8,21 }, stDark);
                p.Pts(new int[] { 12,21, 13,20, 14,20, 15,19, 13,21, 14,21 }, stDark);
                p.Pts(new int[] { 10,2, 11,2, 10,3, 11,3, 9,4, 10,4, 11,4, 12,4, 9,5, 10,5, 11,5, 12,5 }, "#0F766E");
                p.Pts(new int[] { 10,2, 10,3, 10,4 }, "#5EEAD4");
                p.Pts(new int[] { 5,12, 6,12, 7,12, 8,11, 6,13, 7,13 }, "#0F766E");
                p.Pts(new int[] { 16,12, 15,12, 14,12, 13,11, 15,13, 14,13 }, "#0F766E");
                p.Rect(3, 6, 6, 5, "#0D9488");
                p.Rect(4, 5, 5, 6, "#14B8A6");
                p.Rect(5, 6, 3, 3, "#5EEAD4");
                p.Pts(new int[] { 4,5, 5,5, 4,6, 4,7 }, "#99F6E4");
                p.Rect(13, 6, 6, 5, "#0D9488");
                p.Rect(13, 5, 5, 6, "#14B8A6");
                p.Rect(14, 6, 3, 3, "#2DD4BF");
                p.Pts(new int[] { 14,5, 15,5, 17,6 }, "#5EEAD4");
                p.Rect(8, 8, 6, 5, "#2DD4BF");
                p.Rect(9, 10, 4, 4, "#CCFBF1");
                p.Pts(new int[] { 9,14, 10,14, 11,14, 12,14 }, "#5EEAD4");
                p.Set(10, 9, "#FDE047");
                p.Set(11, 9, "#F59E0B");
                p.Set(10, 11, "#F472B6");
                p.Set(11, 12, "#0F766E");
                outlineCol = "#06201E";
            }
            else if (kind == "sunflower")
            {
                p.Rect(10, 14, 2, 8, stDark);
                p.Rect(10, 14, 1, 8, stMid);
                p.Pts(new int[] { 5,18, 6,17, 7,17, 8,18, 9,19, 6,18, 7,18, 8,19 }, stDark);
                p.Pts(new int[] { 6,17, 7,17, 8,18 }, stMid);
                p.Pts(new int[] { 12,19, 13,18, 14,17, 15,17, 16,18, 13,19, 14,18, 15,18 }, stDark);
                p.Pts(new int[] { 14,17, 15,17 }, stMid);
                p.Pts(new int[] { 9,2, 10,1, 11,1, 12,2, 9,3, 10,2, 11,2, 12,3 }, "#FACC15");
                p.Pts(new int[] { 10,1, 11,1 }, "#FEF08A");
                p.Pts(new int[] { 9,14, 10,15, 11,15, 12,14, 9,13, 10,14, 11,14, 12,13 }, "#EAB308");
                p.Pts(new int[] { 3,7, 2,8, 2,9, 3,10, 4,7, 3,8, 3,9, 4,10 }, "#FACC15");
                p.Pts(new int[] { 2,8, 3,8 }, "#FEF08A");
                p.Pts(new int[] { 18,7, 19,8, 19,9, 18,10, 17,7, 18,8, 18,9, 17,10 }, "#EAB308");
                p.Pts(new int[] { 5,3, 6,3, 4,4, 5,4, 6,4, 7,3, 7,4, 4,5, 5,5, 6,5 }, "#FBBF24");
                p.Pts(new int[] { 5,3, 6,3, 5,4 }, "#FEF08A");
                p.Pts(new int[] { 15,3, 16,3, 14,3, 14,4, 15,4, 16,4, 17,4, 15,5, 16,5, 17,5 }, "#F59E0B");
                p.Pts(new int[] { 15,3, 16,3 }, "#FDE047");
                p.Pts(new int[] { 4,11, 5,11, 6,11, 4,12, 5,12, 6,12, 7,12, 5,13, 6,13, 7,13 }, "#F59E0B");
                p.Pts(new int[] { 14,11, 15,11, 16,11, 14,12, 15,12, 16,12, 17,12, 14,13, 15,13, 16,13 }, "#D97706");
                p.Rect(6, 5, 10, 7, "#FACC15");
                p.Rect(7, 4, 8, 9, "#FBBF24");
                p.Rect(7, 6, 8, 5, "#451A03");
                p.Rect(8, 5, 6, 7, "#451A03");
                p.Rect(8, 6, 6, 5, "#78350F");
                p.Pts(new int[] { 8,6, 10,6, 12,6, 9,7, 11,7, 8,8, 10,8, 12,8, 9,9, 11,9, 10,10 }, "#451A03");
                p.Pts(new int[] { 9,6, 11,6, 9,8, 11,8 }, "#B45309");
                outlineCol = "#241205";
            }
            else
            {
                // Flor cósmica nocturna ("Otras cosas giga secretas")
                p.Rect(10, 14, 2, 8, "#0F766E");
                p.Rect(10, 14, 1, 8, "#2DD4BF");
                p.Pts(new int[] { 6,18, 7,17, 8,18, 9,19, 7,18, 8,19 }, "#312E81");
                p.Pts(new int[] { 12,19, 13,18, 14,17, 15,18, 13,19, 14,18 }, "#312E81");
                // Deep indigo diagonal nebula petals
                p.Pts(new int[] { 5,4, 6,4, 6,5, 7,5, 5,5, 7,6, 4,12, 5,12, 6,11, 5,11, 15,4, 16,4, 15,5, 14,5, 16,5, 14,6, 16,12, 17,12, 15,11, 16,11 }, "#4338CA");
                // Cardinal pointed star petals
                p.Pts(new int[] { 10,1, 11,1, 9,2, 10,2, 11,2, 12,2, 9,3, 10,3, 11,3, 12,3, 8,4, 9,4, 10,4, 11,4, 12,4, 13,4 }, "#6366F1");
                p.Pts(new int[] { 10,13, 11,13, 9,12, 10,12, 11,12, 12,12, 9,11, 10,11, 11,11, 12,11, 10,14, 11,14 }, "#4F46E5");
                p.Rect(3, 7, 5, 3, "#6366F1");
                p.Rect(14, 7, 5, 3, "#6366F1");
                p.Set(2, 8, "#818CF8");
                p.Set(19, 8, "#818CF8");
                // Inner glowing starlight ring
                p.Rect(7, 5, 8, 6, "#818CF8");
                p.Pts(new int[] { 10,2, 11,2, 10,3, 11,3, 4,8, 5,8, 16,8, 17,8, 6,5, 15,5, 6,11, 15,11 }, "#C7D2FE");
                p.Pts(new int[] { 10,1, 11,1, 3,8, 18,8 }, "#67E8F9");
                // Radiant golden-white star core
                p.Rect(9, 6, 4, 4, "#6366F1");
                p.Rect(9, 7, 4, 2, "#FDE047");
                p.Rect(10, 6, 2, 4, "#FEF08A");
                p.Set(10, 7, "#FFFFFF");
                p.Set(11, 8, "#E0F2FE");
                // Tiny floating cosmic sparkles
                p.Set(3, 3, "#67E8F9");
                p.Set(18, 3, "#FEF08A");
                p.Set(18, 14, "#C4B5FD");
                outlineCol = "#0D0A24";
            }

            return p.ToBitmap(outlineCol);
        }

        private static void DrawMiniSkyBlossom(PixelGridPainter p, int cx, int cy)
        {
            p.Pts(new int[] { cx,cy-2, cx-2,cy-1, cx+2,cy-1, cx-1,cy+2, cx+1,cy+2 }, "#0284C7");
            p.Pts(new int[] { cx,cy-1, cx-1,cy, cx+1,cy, cx,cy+1, cx-1,cy-1, cx+1,cy-1 }, "#38BDF8");
            p.Pts(new int[] { cx,cy-2, cx-1,cy-1 }, "#BAE6FD");
            p.Set(cx, cy, "#FDE047");
        }

        private void LayoutAgentsView()
        {
            if (AgentsRootTab == null || AgentsColumn == null || AgentsConfigCard == null || AgentsLiveCard == null || AgentsGuideCard == null) return;

            int pad = 28;
            int availW = AgentsRootTab.ClientSize.Width;
            int contentW = Math.Max(600, Math.Min(820, availW - pad * 2));
            int colW = Math.Max(availW, pad * 2 + contentW);
            int innerW = contentW - 40;

            AgentsColumn.SuspendLayout();
            try
            {
                AgentsPageTitleLbl.Location = new Point(pad, 18);
                int subH = MeasureWrappedHeight(AgentsPageSubLbl.Text, BodyFont, contentW);
                AgentsPageSubLbl.SetBounds(pad, 48, contentW, subH);

                int divY = Math.Max(74, 48 + subH + 10);
                AgentsPageDivider.SetBounds(pad, divY, contentW, 1);

                // Card 1: Configuración
                int cfgY = divY + 18;
                AgentsConfigHeadingLbl.Location = new Point(20, 14);
                AgentsSaveFeedbackLbl.SetBounds(contentW - 20 - 160, 17, 160, 18);

                int y = 48;
                AgentsEnabledToggle.SetBounds(20, y, innerW, 28);
                y += 38;

                int qLabelW = 174;
                int qHostW = 206;
                int qHostX = 20 + qLabelW;
                int qHintX = qHostX + qHostW + 12;
                int qHintW = Math.Max(80, 20 + innerW - qHintX);
                AgentsQueenCaptionLbl.SetBounds(20, y + 6, qLabelW, 20);
                AgentsQueenHost.SetBounds(qHostX, y, qHostW, 30);
                AgentsQueenHintLbl.SetBounds(qHintX, y + 7, qHintW, 18);
                y += 42;

                AgentsConfigDiv1.SetBounds(20, y, innerW, 1);
                y += 14;

                int colGap = 24;
                int halfW = Math.Max(180, (innerW - colGap) / 2);
                AgentsShowTokensToggle.SetBounds(20, y, halfW, 26);
                AgentsShowLabelsToggle.SetBounds(20 + halfW + colGap, y, halfW, 26);
                y += 36;

                AgentsQuotaAlertToggle.SetBounds(20, y, halfW, 26);
                AgentsQuotaPctLbl.SetBounds(20 + halfW + colGap, y - 4, halfW, 18);
                AgentsQuotaPctSlider.SetBounds(20 + halfW + colGap, y + 14, halfW, 24);
                y += 48;

                AgentsConfigDiv2.SetBounds(20, y, innerW, 1);
                y += 14;

                AgentsMaxFlowersLbl.SetBounds(20, y, halfW, 18);
                AgentsMaxFlowersSlider.SetBounds(20, y + 20, halfW, 24);

                int speedX = 20 + halfW + colGap;
                AgentsSpeedLbl.SetBounds(speedX, y, halfW, 18);
                int sGap = 8;
                int sBtnW = Math.Max(60, (halfW - sGap * 2) / 3);
                AgentsSpeedSlowBtn.SetBounds(speedX, y + 20, sBtnW, 30);
                AgentsSpeedNormalBtn.SetBounds(speedX + sBtnW + sGap, y + 20, sBtnW, 30);
                AgentsSpeedFastBtn.SetBounds(speedX + (sBtnW + sGap) * 2, y + 20, halfW - (sBtnW + sGap) * 2, 30);
                y += 66;

                AgentsConfigCard.SetBounds(pad, cfgY, contentW, y);

                // Card 2: Estado en vivo y pruebas rápidas
                int liveY = cfgY + y + 16;
                AgentsLiveHeadingLbl.Location = new Point(20, 14);
                int liveSubH = MeasureWrappedHeight(AgentsLiveSubLbl.Text, MetaFont, innerW);
                AgentsLiveSubLbl.SetBounds(20, 40, innerW, liveSubH);

                int boxY = 40 + liveSubH + 12;
                int boxH = 58;
                AgentsLiveBox.SetBounds(20, boxY, innerW, boxH);
                AgentsLiveDot.Location = new Point(16, 18);
                AgentsLivePrimaryLbl.Location = new Point(32, 12);
                AgentsLiveSecondaryLbl.SetBounds(32, 33, Math.Max(180, innerW - 48), 18);
                LayoutAgentsLiveBoxBadge();

                int btnY = boxY + boxH + 14;
                int btnGap = 8;
                int pBtnW = Math.Max(92, (innerW - btnGap * 4) / 5);
                int pBtnWLast = innerW - (pBtnW + btnGap) * 4;
                AgentsDemoQueenBtn.SetBounds(20, btnY, pBtnW, 34);
                AgentsDemoSwarmBtn.SetBounds(20 + (pBtnW + btnGap) * 1, btnY, pBtnW, 34);
                AgentsDemoStatesBtn.SetBounds(20 + (pBtnW + btnGap) * 2, btnY, pBtnW, 34);
                AgentsDemoFlowersBtn.SetBounds(20 + (pBtnW + btnGap) * 3, btnY, pBtnW, 34);
                AgentsDemoLiveBtn.SetBounds(20 + (pBtnW + btnGap) * 4, btnY, pBtnWLast, 34);
                SyncAgentsDemoButtonFonts();

                int liveH = btnY + 34 + 18;
                AgentsLiveCard.SetBounds(pad, liveY, contentW, liveH);

                // Card 3: Guía visual y referencia (compacta)
                int guideY = liveY + liveH + 16;
                AgentsGuideHeadingLbl.Location = new Point(20, 14);
                int guideSubH = MeasureWrappedHeight(AgentsGuideSubLbl.Text, MetaFont, innerW);
                AgentsGuideSubLbl.SetBounds(20, 40, innerW, guideSubH);

                int gBtnY = 40 + guideSubH + 14;
                int gGap = 12;
                int gBtnW = Math.Max(140, (innerW - gGap) / 2);
                AgentsGuideHiveBtn.SetBounds(20, gBtnY, gBtnW, 38);
                AgentsGuideFlowersBtn.SetBounds(20 + gBtnW + gGap, gBtnY, innerW - gBtnW - gGap, 38);

                int guideH = gBtnY + 38 + 18;
                AgentsGuideCard.SetBounds(pad, guideY, contentW, guideH);

                int bottomY = guideY + guideH + 16;
                AgentsBottomSpacer.SetBounds(pad, bottomY, 10, 14);

                int totalH = bottomY + 22;
                if (AgentsColumn.Width != colW || AgentsColumn.Height != totalH)
                {
                    AgentsColumn.Size = new Size(colW, totalH);
                }
            }
            finally
            {
                AgentsColumn.ResumeLayout(false);
            }
        }

        private void ApplyAgentsTheme()
        {
            if (AgentsRootTab == null) return;
            AgentsRootTab.BackColor = Palette.Bg;
            if (AgentsColumn != null) AgentsColumn.BackColor = Palette.Bg;
            if (AgentsPageTitleLbl != null)
            {
                AgentsPageTitleLbl.ForeColor = Palette.Text;
                AgentsPageTitleLbl.BackColor = Palette.Bg;
            }
            if (AgentsPageSubLbl != null)
            {
                AgentsPageSubLbl.ForeColor = Palette.Muted;
                AgentsPageSubLbl.BackColor = Palette.Bg;
            }
            if (AgentsPageDivider != null) AgentsPageDivider.BackColor = Palette.Border;
            if (AgentsBottomSpacer != null) AgentsBottomSpacer.BackColor = Palette.Bg;

            // Card 1
            if (AgentsConfigCard != null)
            {
                AgentsConfigCard.BackColor = Palette.Card;
                AgentsConfigCard.FillColor = Palette.Card;
                AgentsConfigCard.BorderColor = Palette.Border;
                AgentsConfigCard.CornerRadius = Palette.CardRadius;
                AgentsConfigCard.Invalidate();
            }
            if (AgentsConfigHeadingLbl != null)
            {
                AgentsConfigHeadingLbl.ForeColor = Palette.Text;
                AgentsConfigHeadingLbl.BackColor = Palette.Card;
            }
            if (AgentsSaveFeedbackLbl != null)
            {
                AgentsSaveFeedbackLbl.BackColor = Palette.Card;
                AgentsSaveFeedbackLbl.ForeColor = (AgentsSaveFeedbackLbl.Text == "Guardando...") ? Palette.Muted : Palette.Accent;
            }
            if (AgentsEnabledToggle != null) AgentsEnabledToggle.ApplyPalette(Palette);
            if (AgentsQueenCaptionLbl != null)
            {
                AgentsQueenCaptionLbl.ForeColor = Palette.Text;
                AgentsQueenCaptionLbl.BackColor = Palette.Card;
            }
            if (AgentsQueenHost != null) AgentsQueenHost.ApplyPalette(Palette);
            if (AgentsQueenHintLbl != null)
            {
                AgentsQueenHintLbl.ForeColor = Palette.Muted;
                AgentsQueenHintLbl.BackColor = Palette.Card;
            }
            if (AgentsConfigDiv1 != null) AgentsConfigDiv1.BackColor = Palette.Border;
            if (AgentsConfigDiv2 != null) AgentsConfigDiv2.BackColor = Palette.Border;
            if (AgentsShowTokensToggle != null) AgentsShowTokensToggle.ApplyPalette(Palette);
            if (AgentsShowLabelsToggle != null) AgentsShowLabelsToggle.ApplyPalette(Palette);
            if (AgentsQuotaAlertToggle != null) AgentsQuotaAlertToggle.ApplyPalette(Palette);
            if (AgentsQuotaPctLbl != null) AgentsQuotaPctLbl.BackColor = Palette.Card;
            if (AgentsQuotaPctSlider != null) AgentsQuotaPctSlider.ApplyPalette(Palette);
            if (AgentsMaxFlowersLbl != null)
            {
                AgentsMaxFlowersLbl.ForeColor = Palette.Text;
                AgentsMaxFlowersLbl.BackColor = Palette.Card;
            }
            if (AgentsMaxFlowersSlider != null) AgentsMaxFlowersSlider.ApplyPalette(Palette);
            if (AgentsSpeedLbl != null)
            {
                AgentsSpeedLbl.ForeColor = Palette.Text;
                AgentsSpeedLbl.BackColor = Palette.Card;
            }
            UpdateAgentsSpeedButtons();
            UpdateAgentsQuotaSliderEnabled();

            // Card 2
            if (AgentsLiveCard != null)
            {
                AgentsLiveCard.BackColor = Palette.Card;
                AgentsLiveCard.FillColor = Palette.Card;
                AgentsLiveCard.BorderColor = Palette.Border;
                AgentsLiveCard.CornerRadius = Palette.CardRadius;
                AgentsLiveCard.Invalidate();
            }
            if (AgentsLiveHeadingLbl != null)
            {
                AgentsLiveHeadingLbl.ForeColor = Palette.Text;
                AgentsLiveHeadingLbl.BackColor = Palette.Card;
            }
            if (AgentsLiveSubLbl != null)
            {
                AgentsLiveSubLbl.ForeColor = Palette.Muted;
                AgentsLiveSubLbl.BackColor = Palette.Card;
            }
            if (AgentsLiveBox != null)
            {
                AgentsLiveBox.BackColor = Palette.Elevated;
                AgentsLiveBox.FillColor = Palette.Elevated;
                AgentsLiveBox.BorderColor = Palette.Border;
                AgentsLiveBox.CornerRadius = Palette.ControlRadius;
                AgentsLiveBox.Invalidate();
            }
            if (AgentsLiveDot != null)
            {
                AgentsLiveDot.BackColor = Palette.Elevated;
                AgentsLiveDot.Invalidate();
            }
            if (AgentsLivePrimaryLbl != null)
            {
                AgentsLivePrimaryLbl.ForeColor = Palette.Text;
                AgentsLivePrimaryLbl.BackColor = Palette.Elevated;
            }
            if (AgentsLiveSecondaryLbl != null)
            {
                AgentsLiveSecondaryLbl.ForeColor = Palette.Muted;
                AgentsLiveSecondaryLbl.BackColor = Palette.Elevated;
            }
            if (AgentsDemoBadge != null)
            {
                AgentsDemoBadge.BackColor = Palette.AccentDim;
                AgentsDemoBadge.FillColor = Palette.AccentDim;
                AgentsDemoBadge.BorderColor = Palette.Accent;
                AgentsDemoBadge.CornerRadius = Palette.ControlRadius;
                AgentsDemoBadge.Invalidate();
            }
            if (AgentsDemoBadgeLbl != null)
            {
                AgentsDemoBadgeLbl.ForeColor = Palette.Accent;
                AgentsDemoBadgeLbl.BackColor = Palette.AccentDim;
            }

            // Card 3: Guía visual y referencia
            if (AgentsGuideCard != null)
            {
                AgentsGuideCard.BackColor = Palette.Card;
                AgentsGuideCard.FillColor = Palette.Card;
                AgentsGuideCard.BorderColor = Palette.Border;
                AgentsGuideCard.CornerRadius = Palette.CardRadius;
                AgentsGuideCard.Invalidate();
            }
            if (AgentsGuideHeadingLbl != null)
            {
                AgentsGuideHeadingLbl.ForeColor = Palette.Text;
                AgentsGuideHeadingLbl.BackColor = Palette.Card;
            }
            if (AgentsGuideSubLbl != null)
            {
                AgentsGuideSubLbl.ForeColor = Palette.Muted;
                AgentsGuideSubLbl.BackColor = Palette.Card;
            }
            if (AgentsGuideHiveBtn != null)
            {
                AgentsGuideHiveBtn.Variant = "primary";
                AgentsGuideHiveBtn.ApplyPalette(Palette);
                AgentsGuideHiveBtn.Invalidate();
            }
            if (AgentsGuideFlowersBtn != null)
            {
                AgentsGuideFlowersBtn.Variant = "secondary";
                AgentsGuideFlowersBtn.ApplyPalette(Palette);
                AgentsGuideFlowersBtn.Invalidate();
            }

            LastAgentsDemoMode = null;
            string curDemoMode = "";
            try { curDemoMode = AntigravityMonitor.GetRemoteDemoMode(); } catch { }
            UpdateAgentsDemoButtons(curDemoMode);
            RefreshAgentsLiveStatus();
            LayoutAgentsView();
        }
    }
}
