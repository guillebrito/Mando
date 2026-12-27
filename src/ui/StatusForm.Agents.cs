using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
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

        private sealed class AgentFlowerCardRefs
        {
            public AgentFlowerSpec Spec;
            public CardPanel Card;
            public Panel AccentBar;
            public CardPanel SpriteHost;
            public Panel SpriteCanvas;
            public Label TitleLbl;
            public Label BotanicalLbl;
            public Label DescLbl;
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

        // Card 3: Muestrario de Flores
        private CardPanel AgentsFlowersCard;
        private Label AgentsFlowersHeadingLbl;
        private Label AgentsFlowersSubLbl;
        private List<AgentFlowerSpec> AgentFlowerSpecs = new List<AgentFlowerSpec>();
        private List<AgentFlowerCardRefs> AgentFlowerCards = new List<AgentFlowerCardRefs>();
        private Panel AgentsBottomSpacer;

        private System.Windows.Forms.Timer AgentsSaveTimer;
        private System.Windows.Forms.Timer AgentsLiveTimer;
        private System.Windows.Forms.Timer AgentsFeedbackClearTimer;
        private bool SuppressAgentsEvents = false;
        private string CurrentAgentFlightSpeed = "normal";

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

            // ==================== CARD 3: MUESTRARIO DE FLORES ====================
            AgentsFlowersCard = new CardPanel();
            AgentsFlowersCard.CornerRadius = Palette.CardRadius;
            AgentsFlowersCard.BorderThickness = 1;
            AgentsFlowersCard.BackColor = Palette.Card;
            AgentsFlowersCard.FillColor = Palette.Card;
            AgentsFlowersCard.BorderColor = Palette.Border;
            AgentsColumn.Controls.Add(AgentsFlowersCard);

            AgentsFlowersHeadingLbl = new Label();
            AgentsFlowersHeadingLbl.Text = "Muestrario de Flores (10 tipos)";
            AgentsFlowersHeadingLbl.Font = TitleFont;
            AgentsFlowersHeadingLbl.ForeColor = Palette.Text;
            AgentsFlowersHeadingLbl.BackColor = Palette.Card;
            AgentsFlowersHeadingLbl.AutoSize = true;
            AgentsFlowersCard.Controls.Add(AgentsFlowersHeadingLbl);

            AgentsFlowersSubLbl = new Label();
            AgentsFlowersSubLbl.Text = "Cada tipo de tarea que realiza un agente hace florecer una especie distinta en el jardín.";
            AgentsFlowersSubLbl.Font = MetaFont;
            AgentsFlowersSubLbl.ForeColor = Palette.Muted;
            AgentsFlowersSubLbl.BackColor = Palette.Card;
            AgentsFlowersSubLbl.AutoSize = false;
            AgentsFlowersCard.Controls.Add(AgentsFlowersSubLbl);

            BuildAgentFlowerTiles();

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
            RefreshAgentsLiveStatus();
        }

        private void UpdateAgentsDemoButtons(string activeMode)
        {
            string m = (activeMode ?? "").Trim().ToLowerInvariant();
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
            RefreshAgentsLiveStatus();
            LayoutAgentsView();
        }

        private void RefreshAgentsLiveStatus()
        {
            if (AgentsRootTab == null || this.IsDisposed || this.Disposing) return;
            AntigravityMonitor.LiveSummary sum = null;
            string remoteMode = "";
            try
            {
                sum = AntigravityMonitor.GetLiveSummary();
                remoteMode = AntigravityMonitor.GetRemoteDemoMode();
            }
            catch { }

            if (sum != null && !string.IsNullOrEmpty(sum.RemoteDemoMode))
            {
                remoteMode = sum.RemoteDemoMode;
            }
            string demoNorm = (remoteMode ?? "").Trim().ToLowerInvariant();
            UpdateAgentsDemoButtons(demoNorm);

            string badgeText = FormatRemoteDemoBadge(demoNorm);
            if (AgentsDemoBadge != null && AgentsDemoBadgeLbl != null)
            {
                bool showBadge = !string.IsNullOrEmpty(badgeText);
                AgentsDemoBadge.Visible = showBadge;
                if (showBadge) AgentsDemoBadgeLbl.Text = badgeText;
            }

            if (AgentsLivePrimaryLbl != null && AgentsLiveSecondaryLbl != null)
            {
                bool beesOn = AppConfig.AntigravityBeesEnabled;
                if (!beesOn)
                {
                    AgentsLiveDotColor = Palette.Muted;
                    AgentsLivePrimaryLbl.Text = "Visualizador desactivado en el celular";
                    AgentsLiveSecondaryLbl.Text = "Activá el interruptor superior para mostrar la colmena en la pantalla móvil.";
                }
                else if (sum == null)
                {
                    AgentsLiveDotColor = Palette.Muted;
                    AgentsLivePrimaryLbl.Text = "Estado no disponible";
                    AgentsLiveSecondaryLbl.Text = "Sin respuesta de AntigravityMonitor.";
                }
                else if (!string.IsNullOrEmpty(demoNorm))
                {
                    AgentsLiveDotColor = Palette.Accent;
                    string proj = string.IsNullOrEmpty(sum.Project) ? "Vista previa" : sum.Project;
                    AgentsLivePrimaryLbl.Text = string.Format(CultureInfo.InvariantCulture, "Modo prueba activo · {0}", proj);
                    AgentsLiveSecondaryLbl.Text = "Mostrando simulación en el celular. Tocá «Volver a Vivo» para regresar al estado real.";
                }
                else if (sum.Active)
                {
                    AgentsLiveDotColor = sum.QuotaLow ? Palette.Warn : Palette.Ok;
                    string proj = string.IsNullOrEmpty(sum.Project) ? "Antigravity" : sum.Project;
                    string cntLabel = sum.Count == 1 ? "1 agente activo" : string.Format(CultureInfo.InvariantCulture, "{0} agentes activos", sum.Count);
                    AgentsLivePrimaryLbl.Text = string.Format(CultureInfo.InvariantCulture, "En vivo · {0} · {1}", cntLabel, proj);
                }
                else
                {
                    AgentsLiveDotColor = sum.QuotaLow ? Palette.Warn : Palette.Muted;
                    AgentsLivePrimaryLbl.Text = "En espera · Sin agentes activos";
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
                    AgentsLiveSecondaryLbl.Text = parts.Count > 0
                        ? string.Join(" · ", parts.ToArray())
                        : "Colmena en reposo esperando actividad.";
                }
                if (AgentsLiveDot != null) AgentsLiveDot.Invalidate();
            }

            LayoutAgentsLiveBoxBadge();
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

        private void BuildAgentFlowerTiles()
        {
            AgentFlowerCards.Clear();
            for (int i = 0; i < AgentFlowerSpecs.Count; i++)
            {
                AgentFlowerSpec spec = AgentFlowerSpecs[i];
                AgentFlowerCardRefs r = new AgentFlowerCardRefs();
                r.Spec = spec;

                CardPanel card = new CardPanel();
                card.CornerRadius = Palette.ControlRadius;
                card.BorderThickness = 1;
                card.BackColor = Palette.Elevated;
                card.FillColor = Palette.Elevated;
                card.BorderColor = Palette.Border;
                AgentsFlowersCard.Controls.Add(card);
                r.Card = card;

                Panel accentBar = new Panel();
                accentBar.BackColor = spec.AccentColor;
                card.Controls.Add(accentBar);
                r.AccentBar = accentBar;

                CardPanel spriteHost = new CardPanel();
                spriteHost.CornerRadius = Math.Max(6, Palette.ControlRadius);
                spriteHost.BorderThickness = 1;
                spriteHost.BackColor = Palette.Input;
                spriteHost.FillColor = Palette.Input;
                spriteHost.BorderColor = Color.FromArgb(72, spec.AccentColor);
                card.Controls.Add(spriteHost);
                r.SpriteHost = spriteHost;

                Panel spriteCanvas = new Panel();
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
                r.SpriteCanvas = spriteCanvas;

                Label titleLbl = new Label();
                titleLbl.Text = spec.Title;
                titleLbl.Font = BodyBoldFont;
                titleLbl.ForeColor = Palette.Text;
                titleLbl.BackColor = Palette.Elevated;
                titleLbl.AutoSize = false;
                card.Controls.Add(titleLbl);
                r.TitleLbl = titleLbl;

                Label botLbl = new Label();
                botLbl.Text = spec.Botanical;
                botLbl.Font = MetaBoldFont;
                botLbl.ForeColor = spec.AccentColor;
                botLbl.BackColor = Palette.Elevated;
                botLbl.AutoSize = false;
                card.Controls.Add(botLbl);
                r.BotanicalLbl = botLbl;

                Label descLbl = new Label();
                descLbl.Text = spec.Description;
                descLbl.Font = MetaFont;
                descLbl.ForeColor = Palette.Muted;
                descLbl.BackColor = Palette.Elevated;
                descLbl.AutoSize = false;
                card.Controls.Add(descLbl);
                r.DescLbl = descLbl;

                AgentFlowerCards.Add(r);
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
            if (AgentsRootTab == null || AgentsColumn == null || AgentsConfigCard == null || AgentsLiveCard == null || AgentsFlowersCard == null) return;

            int pad = 28;
            int availW = AgentsRootTab.ClientSize.Width;
            int contentW = Math.Max(600, Math.Min(820, availW - pad * 2));
            int colW = Math.Max(availW, pad * 2 + contentW);
            int innerW = contentW - 40;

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

            // Card 3: Muestrario de Flores (2 cols x 5 rows)
            int flY = liveY + liveH + 16;
            AgentsFlowersHeadingLbl.Location = new Point(20, 14);
            int flSubH = MeasureWrappedHeight(AgentsFlowersSubLbl.Text, MetaFont, innerW);
            AgentsFlowersSubLbl.SetBounds(20, 40, innerW, flSubH);

            int gridTop = 40 + flSubH + 14;
            int fGapX = 12;
            int fGapY = 10;
            int tileW = Math.Max(220, (innerW - fGapX) / 2);
            int tileH = 78;

            for (int i = 0; i < AgentFlowerCards.Count; i++)
            {
                AgentFlowerCardRefs r = AgentFlowerCards[i];
                int col = i % 2;
                int row = i / 2;
                int tx = 20 + col * (tileW + fGapX);
                int ty = gridTop + row * (tileH + fGapY);
                r.Card.SetBounds(tx, ty, tileW, tileH);
                r.AccentBar.SetBounds(1, 1, 3, tileH - 2);

                int hostW = 56;
                int hostH = 58;
                r.SpriteHost.SetBounds(12, (tileH - hostH) / 2, hostW, hostH);
                r.SpriteCanvas.SetBounds((hostW - 44) / 2, (hostH - 48) / 2, 44, 48);

                int textX = 78;
                int textW = Math.Max(80, tileW - textX - 10);
                r.TitleLbl.SetBounds(textX, 10, textW, 18);
                r.BotanicalLbl.SetBounds(textX, 28, textW, 16);
                r.DescLbl.SetBounds(textX, 45, textW, 28);
            }

            int rows = (AgentFlowerCards.Count + 1) / 2;
            int flH = gridTop + rows * tileH + Math.Max(0, rows - 1) * fGapY + 20;
            AgentsFlowersCard.SetBounds(pad, flY, contentW, flH);

            int bottomY = flY + flH + 16;
            AgentsBottomSpacer.SetBounds(pad, bottomY, 10, 14);

            int totalH = bottomY + 22;
            if (AgentsColumn.Width != colW || AgentsColumn.Height != totalH)
            {
                AgentsColumn.Size = new Size(colW, totalH);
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

            // Card 3
            if (AgentsFlowersCard != null)
            {
                AgentsFlowersCard.BackColor = Palette.Card;
                AgentsFlowersCard.FillColor = Palette.Card;
                AgentsFlowersCard.BorderColor = Palette.Border;
                AgentsFlowersCard.CornerRadius = Palette.CardRadius;
                AgentsFlowersCard.Invalidate();
            }
            if (AgentsFlowersHeadingLbl != null)
            {
                AgentsFlowersHeadingLbl.ForeColor = Palette.Text;
                AgentsFlowersHeadingLbl.BackColor = Palette.Card;
            }
            if (AgentsFlowersSubLbl != null)
            {
                AgentsFlowersSubLbl.ForeColor = Palette.Muted;
                AgentsFlowersSubLbl.BackColor = Palette.Card;
            }

            for (int i = 0; i < AgentFlowerCards.Count; i++)
            {
                AgentFlowerCardRefs r = AgentFlowerCards[i];
                r.Card.BackColor = Palette.Elevated;
                r.Card.FillColor = Palette.Elevated;
                r.Card.BorderColor = Palette.Border;
                r.Card.CornerRadius = Palette.ControlRadius;
                r.Card.Invalidate();

                r.SpriteHost.BackColor = Palette.Input;
                r.SpriteHost.FillColor = Palette.Input;
                r.SpriteHost.BorderColor = Color.FromArgb(72, r.Spec.AccentColor);
                r.SpriteHost.CornerRadius = Math.Max(6, Palette.ControlRadius);
                r.SpriteHost.Invalidate();

                r.SpriteCanvas.BackColor = Palette.Input;
                r.SpriteCanvas.Invalidate();

                r.TitleLbl.ForeColor = Palette.Text;
                r.TitleLbl.BackColor = Palette.Elevated;
                r.BotanicalLbl.ForeColor = r.Spec.AccentColor;
                r.BotanicalLbl.BackColor = Palette.Elevated;
                r.DescLbl.ForeColor = Palette.Muted;
                r.DescLbl.BackColor = Palette.Elevated;
            }

            RefreshAgentsLiveStatus();
            LayoutAgentsView();
        }
    }
}
