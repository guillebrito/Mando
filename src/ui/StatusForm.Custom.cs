using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Mando
{
    // ==================== BOTONERA, CLIMA/FÚTBOL & ALERTAS HW ====================
    partial class StatusForm : Form
    {
        // Dirty tracking across customizable views
        private bool DeckDirty = false;
        private bool WeatherFootballDirty = false;
        private bool HwAlertsDirty = false;

        // ==================== VIEW 1: BOTONERA Y REGLAS ====================
        private Label DeckPageTitleLbl;
        private Label DeckPageSubLbl;
        private CardPanel DeckDirtyBar;
        private Label DeckDirtyLbl;
        private FlatButton DeckDiscardBtn;
        private FlatButton DeckSaveBtn;
        private Panel DeckPageDivider;

        private FlatButton BtnAdd;
        private FlatButton BtnRestoreDefaults;
        private Label DeckCountLbl;

        private DeckVisualCanvas DeckCanvas;
        private CardPanel InspectorCard;
        private Label InspectorTitleLbl;
        private Label BtnKindBadge;
        private Label BtnLabelCaption;
        private FlatInputHost BtnLabelHost;
        private TextBox BtnLabelBox;
        private Label BtnKindCaption;
        private ComboBox BtnKindCombo;
        private Label BtnMonitorCaption;
        private ComboBox BtnMonitorCombo;
        private Label BtnTargetLbl;
        private FlatInputHost BtnTargetHost;
        private TextBox BtnTargetBox;
        private FlatButton BtnBrowse;
        private FlatButton BtnConfigureFree;
        private Label BtnIconCaption;
        private FlatInputHost BtnIconHost;
        private TextBox BtnIconBox;
        private Label BtnColorCaption;
        private CardPanel BtnColorSwatch;
        private FlatInputHost BtnColorHexHost;
        private TextBox BtnColorHexBox;
        private FlatButton BtnColorPick;
        private FlatButton BtnColorClear;
        private FlatToggle BtnEnabledToggle;
        private FlatButton BtnReplace;
        private FlatButton BtnDelete;
        private Label DeckStatusLbl;

        private Label DeckSizeTitleLbl;
        private FlatButton DeckSizeSmallBtn;
        private FlatButton DeckSizeMediumBtn;
        private FlatButton DeckSizeLargeBtn;

        private CollapsibleSection RulesSection;
        private FlatToggle RuleStremioAudioToggle;
        private FlatToggle RuleStremioMon2Toggle;
        private FlatToggle RuleSwgohEaToggle;

        private List<AppConfig.CustomButtonConfig> WorkingButtons = new List<AppConfig.CustomButtonConfig>();
        private int SelectedBtnIndex = -1;
        private bool SuppressBtnEdit = false;
        private bool SuppressRuleEvents = false;
        private System.Windows.Forms.Timer IconRefreshTimer;

        // ==================== VIEW 2: CLIMA Y FÚTBOL ====================
        private Label WfPageTitleLbl;
        private Label WfPageSubLbl;
        private CardPanel WfDirtyBar;
        private Label WfDirtyLbl;
        private FlatButton WfDiscardBtn;
        private FlatButton WfSaveBtn;
        private Panel WfPageDivider;

        private CardPanel WeatherCard;
        private FlatToggle WeatherAutoToggle;
        private FlatInputHost CitySearchHost;
        private TextBox CitySearchBox;
        private FlatButton CitySearchBtn;
        private ComboBox CityResultsCombo;
        private Label WeatherFeedbackLbl;

        private CollapsibleSection FootballTeamsSection;
        private Panel TeamsWrap;
        private CheckedListBox TeamsCheckedList;
        private Label ExtraTeamsLbl;
        private FlatInputHost ExtraTeamsHost;
        private TextBox ExtraTeamsBox;
        private CollapsibleSection FootballRulesSection;
        private Label FootballRulesHintLbl;
        private FlatToggle FavAutoAlertsToggle;
        private FlatToggle FavAlertGoalsToggle;
        private FlatToggle FavAlertKickoffToggle;
        private FlatToggle FavAlertRedCardsToggle;
        private FlatToggle FavAlertYellowCardsToggle;
        private FlatToggle FavFinalOverlayToggle;
        private FlatToggle FavChampionOverlayToggle;
        private FlatToggle FavGoalJumpScreenToggle;
        private FlatToggle FavAlertVibrationToggle;
        private FlatToggle AutoStadiumToggle;
        private FlatToggle[] FootballRuleToggles;

        private string SelectedCityName = "";
        private string SelectedCityLat = "";
        private string SelectedCityLon = "";
        private string LastCitySearchQuery = "";
        private int CitySearchSeq = 0;
        private bool SuppressWeatherEvents = false;
        private bool SuppressCitySelectEvent = false;
        private bool SuppressTeamsEvents = false;

        // ==================== VIEW 3: ALERTAS HW ====================
        private Label HwPageTitleLbl;
        private Label HwPageSubLbl;
        private CardPanel HwDirtyBar;
        private Label HwDirtyLbl;
        private FlatButton HwDiscardBtn;
        private FlatButton HwSaveBtn;
        private Panel HwPageDivider;

        private CardPanel HwCard;
        private FlatToggle HwAlertsEnabledToggle;
        private Label CpuTempLbl;
        private FlatInputHost CpuTempHost;
        private NumericUpDown CpuTempInput;
        private Label GpuTempLbl;
        private FlatInputHost GpuTempHost;
        private NumericUpDown GpuTempInput;
        private Label DiskLowLbl;
        private FlatInputHost DiskLowHost;
        private NumericUpDown DiskLowInput;
        private Label HwHelperLbl;
        private Label HwAlertsFeedbackLbl;
        private FlatButton HwTestAlertBtn;
        private CardPanel BattTempCard;
        private FlatToggle BattTempAlertsEnabledToggle;
        private Label BattTempWarnLbl;
        private FlatInputHost BattTempWarnHost;
        private NumericUpDown BattTempWarnInput;
        private Label BattTempCritLbl;
        private FlatInputHost BattTempCritHost;
        private NumericUpDown BattTempCritInput;
        private Label BattTempHelperLbl;
        private Label BattTempFeedbackLbl;
        private bool SuppressHwEvents = false;

        private static readonly string[] PresetTeams = new string[]
        {
            "Boca Juniors",
            "San Martín de Tucumán",
            "Argentina",
            "River Plate",
            "Independiente",
            "Racing Club",
            "San Lorenzo",
            "Atlético Tucumán",
            "Real Madrid",
            "Barcelona",
            "Inter Miami",
            "Brasil",
            "España"
        };

        // ==================== UNIFIED DIRTY API ====================
        public bool HasUnsavedChanges()
        {
            return DeckDirty || WeatherFootballDirty || HwAlertsDirty || VoiceDirty;
        }

        public void SaveActiveDirtyView()
        {
            if (ActiveTopTab == 1 && DeckDirty)
            {
                SaveButtonsToConfig();
                return;
            }
            if (ActiveTopTab == 2 && WeatherFootballDirty)
            {
                SaveWeatherAndFootballToConfig();
                return;
            }
            if (ActiveTopTab == 3 && HwAlertsDirty)
            {
                SaveHwAlertsToConfig();
                return;
            }
            if (ActiveTopTab == 5 && VoiceDirty)
            {
                SaveVoiceToConfig();
                return;
            }
            if (DeckDirty) SaveButtonsToConfig();
            else if (WeatherFootballDirty) SaveWeatherAndFootballToConfig();
            else if (HwAlertsDirty) SaveHwAlertsToConfig();
            else if (VoiceDirty) SaveVoiceToConfig();
        }

        private bool SaveAllDirtyViews()
        {
            if (DeckDirty && !SaveButtonsToConfig())
            {
                SelectTopTab(1);
                return false;
            }
            if (WeatherFootballDirty && !SaveWeatherAndFootballToConfig())
            {
                SelectTopTab(2);
                return false;
            }
            if (HwAlertsDirty && !SaveHwAlertsToConfig())
            {
                SelectTopTab(3);
                return false;
            }
            if (VoiceDirty && !SaveVoiceToConfig())
            {
                SelectTopTab(5);
                return false;
            }
            return true;
        }

        private void DiscardAllDirtyViews()
        {
            if (DeckDirty) DiscardDeckChanges();
            if (WeatherFootballDirty) DiscardWeatherFootballChanges();
            if (HwAlertsDirty) DiscardHwAlertsChanges();
            if (VoiceDirty) DiscardVoiceChanges();
        }

        private void BuildDirtyBar(Control parent, out CardPanel bar, out Label lbl, out FlatButton discardBtn, out FlatButton saveBtn, EventHandler onDiscard, EventHandler onSave)
        {
            bar = new CardPanel();
            bar.CornerRadius = 8;
            bar.FillColor = Palette.WarnBg;
            bar.BackColor = Palette.WarnBg;
            bar.BorderColor = Palette.Warn;
            bar.BorderThickness = 1;
            bar.Size = new Size(388, 36);
            bar.Visible = false;
            parent.Controls.Add(bar);

            lbl = new Label();
            lbl.Text = "Cambios sin guardar";
            lbl.Font = MetaBoldFont;
            lbl.ForeColor = Palette.Warn;
            lbl.BackColor = Palette.WarnBg;
            lbl.Location = new Point(12, 6);
            lbl.Size = new Size(142, 24);
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            bar.Controls.Add(lbl);

            discardBtn = MakeFlatButton(bar, "Descartar", 158, 4, 86, 28, "ghost");
            discardBtn.Click += onDiscard;

            saveBtn = MakeFlatButton(bar, "Guardar cambios", 250, 4, 130, 28, "primary");
            saveBtn.Click += onSave;
        }

        private void ApplyCustomDirtyBarTheme()
        {
            if (DeckDirtyBar != null)
            {
                DeckDirtyBar.FillColor = Palette.WarnBg;
                DeckDirtyBar.BackColor = Palette.WarnBg;
                DeckDirtyBar.BorderColor = Palette.Warn;
                DeckDirtyBar.CornerRadius = Palette.ControlRadius;
                DeckDirtyLbl.ForeColor = Palette.Warn;
                DeckDirtyLbl.BackColor = Palette.WarnBg;
                DeckDirtyBar.Invalidate();
            }
            if (WfDirtyBar != null)
            {
                WfDirtyBar.FillColor = Palette.WarnBg;
                WfDirtyBar.BackColor = Palette.WarnBg;
                WfDirtyBar.BorderColor = Palette.Warn;
                WfDirtyBar.CornerRadius = Palette.ControlRadius;
                WfDirtyLbl.ForeColor = Palette.Warn;
                WfDirtyLbl.BackColor = Palette.WarnBg;
                WfDirtyBar.Invalidate();
            }
            if (HwDirtyBar != null)
            {
                HwDirtyBar.FillColor = Palette.WarnBg;
                HwDirtyBar.BackColor = Palette.WarnBg;
                HwDirtyBar.BorderColor = Palette.Warn;
                HwDirtyBar.CornerRadius = Palette.ControlRadius;
                HwDirtyLbl.ForeColor = Palette.Warn;
                HwDirtyLbl.BackColor = Palette.WarnBg;
                HwDirtyBar.Invalidate();
            }
            UpdateKindBadgeStyle();
            UpdateDeckSizeButtons();
        }

        private void SetDeckDirty(bool dirty)
        {
            DeckDirty = dirty;
            if (DeckDirtyBar != null) DeckDirtyBar.Visible = dirty;
            SyncNavDirtyDots();
        }

        private void SetWeatherFootballDirty(bool dirty)
        {
            WeatherFootballDirty = dirty;
            if (WfDirtyBar != null) WfDirtyBar.Visible = dirty;
            SyncNavDirtyDots();
        }

        private void SetHwAlertsDirty(bool dirty)
        {
            HwAlertsDirty = dirty;
            if (HwDirtyBar != null) HwDirtyBar.Visible = dirty;
            SyncNavDirtyDots();
        }

        // ==================== VIEW 1: BOTONERA Y REGLAS ====================
        private void BuildViewDeckAndRules(Panel panel)
        {
            DeckPageTitleLbl = new Label();
            DeckPageTitleLbl.Text = "Botonera";
            DeckPageTitleLbl.Font = DisplayFont;
            DeckPageTitleLbl.Location = new Point(20, 14);
            DeckPageTitleLbl.AutoSize = true;
            panel.Controls.Add(DeckPageTitleLbl);
            BodyLabels.Add(DeckPageTitleLbl);

            DeckPageSubLbl = MakeMutedLabel(
                panel,
                "Arrastrá cualquier botón para reordenarlo como en el celular.",
                20, 41, 380, 18
            );
            DeckPageSubLbl.Font = MetaFont;

            BuildDirtyBar(
                panel,
                out DeckDirtyBar,
                out DeckDirtyLbl,
                out DeckDiscardBtn,
                out DeckSaveBtn,
                delegate { DiscardDeckChanges(); },
                delegate { SaveButtonsToConfig(); }
            );

            DeckPageDivider = new Panel();
            DeckPageDivider.Location = new Point(20, 62);
            DeckPageDivider.Size = new Size(760, 1);
            panel.Controls.Add(DeckPageDivider);
            DividerPanels.Add(DeckPageDivider);

            // Toolbar row (includes inline icon size selector for zero-scroll density)
            BtnAdd = MakeFlatButton(panel, "+ Agregar botón", 20, 70, 132, 30, "primary");
            BtnAdd.Click += delegate { AddCustomButton(); };

            BtnRestoreDefaults = MakeFlatButton(panel, "Restaurar", 158, 70, 82, 30, "ghost");
            BtnRestoreDefaults.Click += delegate { RestoreDefaultButtons(); };

            DeckCountLbl = MakeMutedLabel(panel, "", 248, 76, 180, 18);
            DeckCountLbl.TextAlign = ContentAlignment.MiddleLeft;

            DeckSizeTitleLbl = MakeMutedLabel(panel, "Íconos:", 460, 76, 48, 18);
            DeckSizeTitleLbl.TextAlign = ContentAlignment.MiddleRight;

            DeckSizeSmallBtn = MakeFlatButton(panel, "Chico", 514, 71, 56, 28, "segmented");
            DeckSizeSmallBtn.Font = MetaFont;
            DeckSizeSmallBtn.Click += delegate { SetDeckIconSize("small"); };
            DeckSizeMediumBtn = MakeFlatButton(panel, "Medio", 574, 71, 58, 28, "segmented-active");
            DeckSizeMediumBtn.Font = MetaBoldFont;
            DeckSizeMediumBtn.Click += delegate { SetDeckIconSize("medium"); };
            DeckSizeLargeBtn = MakeFlatButton(panel, "Grande", 636, 71, 62, 28, "segmented");
            DeckSizeLargeBtn.Font = MetaFont;
            DeckSizeLargeBtn.Click += delegate { SetDeckIconSize("large"); };
            if (SharedToolTip != null)
            {
                SharedToolTip.SetToolTip(DeckSizeSmallBtn, "Tamaño de íconos en el celular: Chico (en vivo)");
                SharedToolTip.SetToolTip(DeckSizeMediumBtn, "Tamaño de íconos en el celular: Medio (en vivo)");
                SharedToolTip.SetToolTip(DeckSizeLargeBtn, "Tamaño de íconos en el celular: Grande (en vivo)");
            }
            UpdateDeckSizeButtons();

            // Left: Visual drag-and-drop mobile mirror canvas
            DeckCanvas = new DeckVisualCanvas();
            DeckCanvas.Location = new Point(20, 108);
            DeckCanvas.Size = new Size(460, 340);
            DeckCanvas.SetPalette(Palette);
            DeckCanvas.SelectionChanged += delegate(object sender, DeckSelectionEventArgs e)
            {
                SelectedBtnIndex = e.DataIndex;
                LoadSelectedButtonIntoEditor();
            };
            DeckCanvas.OrderChanged += delegate(object sender, DeckReorderEventArgs e)
            {
                OnDeckOrderChanged(e.FromDataIndex, e.ToDataIndex);
            };
            panel.Controls.Add(DeckCanvas);

            // Right: Compact Inspector card (all fields preserved within 356px min height)
            InspectorCard = MakeCard(panel, 492, 108, 284, 360, "", false);

            InspectorTitleLbl = new Label();
            InspectorTitleLbl.Text = "Inspector";
            InspectorTitleLbl.Font = TitleFont;
            InspectorTitleLbl.Location = new Point(14, 7);
            InspectorTitleLbl.AutoSize = true;
            InspectorCard.Controls.Add(InspectorTitleLbl);
            HeadingLabels.Add(InspectorTitleLbl);

            BtnKindBadge = new Label();
            BtnKindBadge.Text = "INTEGRADO";
            BtnKindBadge.Font = MetaBoldFont;
            BtnKindBadge.TextAlign = ContentAlignment.MiddleCenter;
            BtnKindBadge.Location = new Point(176, 10);
            BtnKindBadge.Size = new Size(94, 20);
            InspectorCard.Controls.Add(BtnKindBadge);

            BtnLabelCaption = MakeMutedLabel(InspectorCard, "Nombre", 14, 36, 120, 15);
            BtnLabelBox = new TextBox();
            BtnLabelBox.BorderStyle = BorderStyle.None;
            BtnLabelBox.Font = BodyFont;
            BtnLabelBox.TextChanged += delegate { ApplyEditorToSelected(); };
            BtnLabelHost = MakeInputHost(InspectorCard, BtnLabelBox, 14, 51, 256, 28);

            BtnKindCaption = MakeMutedLabel(InspectorCard, "Tipo", 14, 84, 100, 15);
            BtnKindCombo = new DarkComboBox();
            BtnKindCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            BtnKindCombo.Location = new Point(14, 100);
            BtnKindCombo.Size = new Size(124, 26);
            BtnKindCombo.Items.Add("Integrado");
            BtnKindCombo.Items.Add("Programa (.exe)");
            BtnKindCombo.Items.Add("Página Web");
            BtnKindCombo.Items.Add("Espacio libre");
            BtnKindCombo.Items.Add("Macro (Atajo)");
            AttachDarkCombo(BtnKindCombo);
            BtnKindCombo.SelectedIndexChanged += delegate { ApplyEditorToSelected(); };
            InspectorCard.Controls.Add(BtnKindCombo);

            BtnMonitorCaption = MakeMutedLabel(InspectorCard, "Monitor", 146, 84, 100, 15);
            BtnMonitorCombo = new DarkComboBox();
            BtnMonitorCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            BtnMonitorCombo.Location = new Point(146, 100);
            BtnMonitorCombo.Size = new Size(124, 26);
            BtnMonitorCombo.Items.Add("Automático");
            BtnMonitorCombo.Items.Add("Principal");
            BtnMonitorCombo.Items.Add("Secundario");
            AttachDarkCombo(BtnMonitorCombo);
            BtnMonitorCombo.SelectedIndexChanged += delegate { ApplyEditorToSelected(); };
            InspectorCard.Controls.Add(BtnMonitorCombo);

            BtnTargetLbl = MakeMutedLabel(InspectorCard, "Destino (.exe o URL)", 14, 132, 256, 15);
            BtnTargetBox = new TextBox();
            BtnTargetBox.BorderStyle = BorderStyle.None;
            BtnTargetBox.Font = BodyFont;
            BtnTargetBox.TextChanged += delegate { ApplyEditorToSelected(true); };
            BtnTargetHost = MakeInputHost(InspectorCard, BtnTargetBox, 14, 148, 176, 28);

            BtnBrowse = MakeFlatButton(InspectorCard, "Examinar", 196, 148, 74, 28, "secondary");
            BtnBrowse.Font = MetaBoldFont;
            BtnBrowse.Click += delegate { BrowseButtonTarget(); };

            BtnConfigureFree = MakeFlatButton(InspectorCard, "Elegir botón para este espacio", 14, 148, 256, 28, "primary");
            BtnConfigureFree.Visible = false;
            BtnConfigureFree.Click += delegate { ReplaceSelectedButton(); };

            BtnIconCaption = MakeMutedLabel(InspectorCard, "Ícono (opcional)", 14, 182, 200, 15);
            BtnIconBox = new TextBox();
            BtnIconBox.BorderStyle = BorderStyle.None;
            BtnIconBox.Font = MetaFont;
            BtnIconBox.TextChanged += delegate { ApplyEditorToSelected(true); };
            BtnIconHost = MakeInputHost(InspectorCard, BtnIconBox, 14, 198, 256, 28);

            IconRefreshTimer = new System.Windows.Forms.Timer();
            IconRefreshTimer.Interval = 250;
            IconRefreshTimer.Tick += delegate
            {
                if (IconRefreshTimer != null) IconRefreshTimer.Stop();
                SyncDeckCanvas();
            };

            BtnColorCaption = MakeMutedLabel(InspectorCard, "Color", 14, 232, 60, 15);
            BtnColorSwatch = new CardPanel();
            BtnColorSwatch.Location = new Point(14, 248);
            BtnColorSwatch.Size = new Size(28, 28);
            BtnColorSwatch.BorderThickness = 1;
            BtnColorSwatch.CornerRadius = Palette.ControlRadius;
            BtnColorSwatch.BorderColor = Palette.BorderControl;
            BtnColorSwatch.FillColor = Palette.Elevated;
            BtnColorSwatch.BackColor = Palette.Elevated;
            BtnColorSwatch.Cursor = Cursors.Hand;
            BtnColorSwatch.Click += delegate { PickButtonColor(); };
            InspectorCard.Controls.Add(BtnColorSwatch);

            BtnColorHexBox = new TextBox();
            BtnColorHexBox.BorderStyle = BorderStyle.None;
            BtnColorHexBox.Font = MonoFont;
            BtnColorHexBox.MaxLength = 7;
            BtnColorHexBox.TextChanged += delegate { OnColorHexChanged(); };
            BtnColorHexHost = MakeInputHost(InspectorCard, BtnColorHexBox, 48, 248, 86, 28);

            BtnColorPick = MakeFlatButton(InspectorCard, "Elegir", 140, 248, 62, 28, "secondary");
            BtnColorPick.Font = MetaBoldFont;
            BtnColorPick.Click += delegate { PickButtonColor(); };

            BtnColorClear = MakeFlatButton(InspectorCard, "Limpiar", 208, 248, 62, 28, "ghost");
            BtnColorClear.Font = MetaBoldFont;
            BtnColorClear.Click += delegate { ClearButtonColor(); };

            BtnEnabledToggle = MakeFlatToggle(InspectorCard, "Habilitado en la botonera", 14, 284, 256, 24);
            BtnEnabledToggle.CheckedChanged += delegate { ApplyEditorToSelected(); };

            BtnReplace = MakeFlatButton(InspectorCard, "Reemplazar", 14, 314, 125, 30, "secondary");
            BtnReplace.Click += delegate { ReplaceSelectedButton(); };

            BtnDelete = MakeFlatButton(InspectorCard, "Eliminar", 145, 314, 125, 30, "danger");
            BtnDelete.Click += delegate { DeleteSelectedButton(); };

            DeckStatusLbl = MakeMutedLabel(panel, "", 20, 452, 460, 18);

            // Automatic rules in CollapsibleSection (collapsed by default with live summary)
            RulesSection = MakeCollapsibleSection(panel, "Reglas automáticas", "", 92, false);
            RulesSection.ExpandedChanged += delegate { LayoutDeckView(panel); };

            RuleStremioAudioToggle = MakeFlatToggle(
                RulesSection.BodyPanel,
                "Stremio: cambiar audio a " + GetStremioAudioDeviceLabel() + " al abrir y restaurar al cerrar",
                14, 8, 720, 24
            );
            RuleStremioAudioToggle.CheckedChanged += delegate
            {
                if (SuppressRuleEvents) return;
                AppConfig.StremioAutoAudio = RuleStremioAudioToggle.Checked;
                SaveRules("Audio Stremio: " + (AppConfig.StremioAutoAudio ? "activo" : "inactivo"));
            };

            RuleStremioMon2Toggle = MakeFlatToggle(
                RulesSection.BodyPanel,
                "Stremio: abrir en su monitor configurado y presionar F (pantalla completa)",
                14, 36, 720, 24
            );
            RuleStremioMon2Toggle.CheckedChanged += delegate
            {
                if (SuppressRuleEvents) return;
                AppConfig.StremioMonitor2Fullscreen = RuleStremioMon2Toggle.Checked;
                SaveRules("Monitor 2 Stremio: " + (AppConfig.StremioMonitor2Fullscreen ? "activo" : "inactivo"));
            };

            RuleSwgohEaToggle = MakeFlatToggle(
                RulesSection.BodyPanel,
                "SWGoH: cerrar / ocultar automáticamente EA Desktop al cerrar el juego",
                14, 64, 720, 24
            );
            RuleSwgohEaToggle.CheckedChanged += delegate
            {
                if (SuppressRuleEvents) return;
                AppConfig.SwgohHideEaApp = RuleSwgohEaToggle.Checked;
                SaveRules("EA Desktop SWGoH: " + (AppConfig.SwgohHideEaApp ? "activo" : "inactivo"));
            };

            panel.Resize += delegate { LayoutDeckView(panel); };
            LayoutDeckView(panel);
        }

        private void LayoutDeckView(Panel panel)
        {
            if (DeckCanvas == null || InspectorCard == null || RulesSection == null) return;
            int pad = 20;
            int sx = panel.AutoScrollPosition.X;
            int sy = panel.AutoScrollPosition.Y;
            int totalW = Math.Max(660, panel.ClientSize.Width - pad * 2);
            int totalH = Math.Max(540, panel.ClientSize.Height);

            panel.SuspendLayout();
            try
            {
                DeckPageTitleLbl.Location = new Point(pad + sx, 8 + sy);
                DeckDirtyBar.Location = new Point(pad + sx + totalW - DeckDirtyBar.Width, 14 + sy);
                int subY = Math.Max(42, 8 + DeckPageTitleLbl.PreferredHeight + 1);
                DeckPageSubLbl.SetBounds(pad + sx, subY + sy, Math.Max(220, totalW - DeckDirtyBar.Width - 12), 18);
                int divY = subY + 21;
                DeckPageDivider.SetBounds(pad + sx, divY + sy, totalW, 1);

                // Toolbar row
                int toolY = divY + 8;
                BtnAdd.SetBounds(pad + sx, toolY + sy, 132, 30);
                BtnRestoreDefaults.SetBounds(pad + sx + 138, toolY + sy, 82, 30);

                int szGap = 4;
                int wLarge = 62;
                int wMed = 58;
                int wSmall = 56;
                int rightEdge = pad + sx + totalW;
                DeckSizeLargeBtn.SetBounds(rightEdge - wLarge, toolY + 1 + sy, wLarge, 28);
                DeckSizeMediumBtn.SetBounds(DeckSizeLargeBtn.Left - szGap - wMed, toolY + 1 + sy, wMed, 28);
                DeckSizeSmallBtn.SetBounds(DeckSizeMediumBtn.Left - szGap - wSmall, toolY + 1 + sy, wSmall, 28);
                DeckSizeTitleLbl.SetBounds(DeckSizeSmallBtn.Left - 52, toolY + 6 + sy, 48, 18);

                int countX = BtnRestoreDefaults.Right + 10;
                int countW = Math.Max(60, DeckSizeTitleLbl.Left - countX - 6);
                DeckCountLbl.SetBounds(countX, toolY + 6 + sy, countW, 18);

                // Split (canvas + inspector) adapts dynamically when RulesSection expands so everything fits cleanly
                int splitY = toolY + 38;
                int gap = 12;
                int inspectorW = 284;
                int canvasW = Math.Max(340, totalW - inspectorW - gap);
                int rulesH = RulesSection.GetPreferredHeight();
                int availSplit = totalH - splitY - 10 - rulesH - 12;
                int splitH = Math.Max(350, Math.Min(410, availSplit));
                int canvasH = Math.Max(328, splitH - 22);

                DeckCanvas.SetBounds(pad + sx, splitY + sy, canvasW, canvasH);
                DeckStatusLbl.SetBounds(pad + sx, splitY + sy + canvasH + 4, canvasW, 18);
                InspectorCard.SetBounds(pad + sx + canvasW + gap, splitY + sy, inspectorW, splitH);

                int rulesY = splitY + splitH + 10;
                RulesSection.SetBounds(pad + sx, rulesY + sy, totalW, rulesH);
                int rw = Math.Max(200, totalW - 30);
                RuleStremioAudioToggle.SetBounds(14, 8, rw, 24);
                RuleStremioMon2Toggle.SetBounds(14, 36, rw, 24);
                RuleSwgohEaToggle.SetBounds(14, 64, rw, 24);
            }
            finally
            {
                panel.ResumeLayout(true);
            }
            SyncTabScrollReset(panel, RulesSection.Bottom + 12);
        }

        private void SetDeckIconSize(string size)
        {
            AppConfig.DeckIconSize = AppConfig.SanitizeDeckIconSize(size);
            AppConfig.Save(Program.BaseDir);
            UpdateDeckSizeButtons();
            if (DeckStatusLbl != null)
            {
                string label = (AppConfig.DeckIconSize == "small") ? "Chico"
                    : ((AppConfig.DeckIconSize == "large") ? "Grande" : "Medio");
                DeckStatusLbl.Text = "Tamaño de íconos: " + label + " (sincronizado)";
            }
        }

        private void UpdateDeckSizeButtons()
        {
            if (DeckSizeSmallBtn == null || DeckSizeMediumBtn == null || DeckSizeLargeBtn == null) return;
            string cur = AppConfig.SanitizeDeckIconSize(AppConfig.DeckIconSize);
            ApplyDeckSizeBtnState(DeckSizeSmallBtn, cur == "small");
            ApplyDeckSizeBtnState(DeckSizeMediumBtn, cur == "medium");
            ApplyDeckSizeBtnState(DeckSizeLargeBtn, cur == "large");
        }

        private void ApplyDeckSizeBtnState(FlatButton btn, bool active)
        {
            btn.Variant = active ? "segmented-active" : "segmented";
            btn.Font = active ? MetaBoldFont : MetaFont;
            btn.ApplyPalette(Palette);
            btn.Invalidate();
        }

        private void UpdateKindBadgeStyle()
        {
            if (BtnKindBadge == null) return;
            BtnKindBadge.BackColor = Palette.AccentDim;
            BtnKindBadge.ForeColor = Palette.Accent;
        }

        private void OnDeckOrderChanged(int fromIdx, int toIdx)
        {
            if (fromIdx < 0 || fromIdx >= WorkingButtons.Count) return;
            if (toIdx < 0 || toIdx >= WorkingButtons.Count) return;
            if (fromIdx == toIdx) return;

            AppConfig.CustomButtonConfig moved = WorkingButtons[fromIdx];
            WorkingButtons.RemoveAt(fromIdx);
            WorkingButtons.Insert(toIdx, moved);
            SelectedBtnIndex = toIdx;
            SetDeckDirty(true);
            SyncDeckCanvas();
            LoadSelectedButtonIntoEditor();
            UpdateDeckCountText("Orden modificado");
        }

        private void SyncDeckCanvas()
        {
            if (DeckCanvas == null) return;
            DeckCanvas.SetButtons(WorkingButtons, SelectedBtnIndex);
        }

        private void UpdateDeckCountText(string extraStatus)
        {
            int enabledCount = 0;
            for (int i = 0; i < WorkingButtons.Count; i++)
            {
                if (!WorkingButtons[i].Enabled) continue;
                enabledCount++;
            }
            if (DeckCountLbl != null)
            {
                DeckCountLbl.Text = "Botones activos: " + enabledCount + " / " + WorkingButtons.Count;
            }
            if (DeckStatusLbl != null && extraStatus != null)
            {
                DeckStatusLbl.Text = extraStatus;
            }
        }

        private void LoadButtonsFromConfig()
        {
            if (IconRefreshTimer != null) IconRefreshTimer.Stop();
            WorkingButtons = AppConfig.GetCustomButtonsSnapshot();
            SelectedBtnIndex = WorkingButtons.Count > 0 ? 0 : -1;
            if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
            SyncDeckCanvas();
            LoadSelectedButtonIntoEditor();
            SetDeckDirty(false);
            UpdateDeckCountText("");
        }

        private void DiscardDeckChanges()
        {
            LoadButtonsFromConfig();
            UpdateDeckCountText("Cambios descartados");
        }

        private void LoadSelectedButtonIntoEditor()
        {
            if (BtnLabelBox == null) return;
            SuppressBtnEdit = true;
            try
            {
                int idx = SelectedBtnIndex;
                bool has = idx >= 0 && idx < WorkingButtons.Count;

                BtnEnabledToggle.Enabled = has;
                BtnReplace.Enabled = has;
                BtnLabelBox.Enabled = has;
                BtnMonitorCombo.Enabled = has;
                BtnIconBox.Enabled = has;
                BtnColorHexBox.Enabled = has;
                BtnColorPick.Enabled = has;
                BtnColorClear.Enabled = has;
                BtnColorSwatch.Enabled = has;
                BtnDelete.Enabled = has;

                if (!has)
                {
                    BtnKindCombo.Enabled = false;
                    BtnKindBadge.Text = "NINGUNO";
                    BtnTargetBox.Enabled = false;
                    BtnTargetHost.Visible = true;
                    BtnTargetHost.Size = new Size(176, 28);
                    BtnBrowse.Enabled = false;
                    BtnBrowse.Visible = true;
                    BtnConfigureFree.Visible = false;
                    BtnTargetLbl.Text = "Destino (.exe o URL)";
                    BtnLabelBox.Text = "";
                    BtnTargetBox.Text = "";
                    BtnIconBox.Text = "";
                    BtnColorHexBox.Text = "";
                    BtnEnabledToggle.SetCheckedSilent(false);
                    UpdateColorSwatchPreview();
                    return;
                }

                AppConfig.CustomButtonConfig b = WorkingButtons[idx];
                string kind = (b.Kind ?? "builtin").ToLowerInvariant();
                bool isBuiltin = (kind == "builtin");
                bool isFree = (kind == "free");
                bool isMacro = (kind == "macro");

                BtnEnabledToggle.SetCheckedSilent(b.Enabled);
                BtnLabelBox.Text = b.Label ?? "";
                BtnTargetBox.Text = b.Target ?? "";
                BtnIconBox.Text = b.Icon ?? "";
                BtnColorHexBox.Text = b.Color ?? "";

                if (isMacro)
                {
                    BtnKindCombo.SelectedIndex = 4;
                    BtnKindBadge.Text = "MACRO";
                }
                else if (isFree)
                {
                    BtnKindCombo.SelectedIndex = 3;
                    BtnKindBadge.Text = "LIBRE";
                }
                else if (kind == "url")
                {
                    BtnKindCombo.SelectedIndex = 2;
                    BtnKindBadge.Text = "WEB";
                }
                else if (kind == "app")
                {
                    BtnKindCombo.SelectedIndex = 1;
                    BtnKindBadge.Text = "PROGRAMA";
                }
                else
                {
                    BtnKindCombo.SelectedIndex = 0;
                    BtnKindBadge.Text = "INTEGRADO";
                }

                if (string.Equals(b.Monitor, "primary", StringComparison.OrdinalIgnoreCase)) BtnMonitorCombo.SelectedIndex = 1;
                else if (string.Equals(b.Monitor, "secondary", StringComparison.OrdinalIgnoreCase)) BtnMonitorCombo.SelectedIndex = 2;
                else BtnMonitorCombo.SelectedIndex = 0;

                UpdateSlotEditorMode(isBuiltin, isFree, isMacro);
                UpdateColorSwatchPreview();
                UpdateKindBadgeStyle();
            }
            finally
            {
                SuppressBtnEdit = false;
            }
        }

        private void UpdateSlotEditorMode(bool isBuiltin, bool isFree, bool isMacro)
        {
            BtnKindCombo.Enabled = (SelectedBtnIndex >= 0 && SelectedBtnIndex < WorkingButtons.Count);
            if (isFree)
            {
                BtnTargetLbl.Text = "Espacio libre";
                BtnTargetHost.Visible = false;
                BtnTargetBox.Enabled = false;
                BtnBrowse.Visible = false;
                BtnBrowse.Enabled = false;
                BtnConfigureFree.Visible = true;
                BtnConfigureFree.Enabled = true;
                BtnKindBadge.Text = "LIBRE";
            }
            else if (isMacro)
            {
                BtnTargetLbl.Text = "Atajo (ej. CTRL+ALT+F10, WIN+G)";
                BtnConfigureFree.Visible = false;
                BtnBrowse.Visible = false;
                BtnBrowse.Enabled = false;
                BtnTargetHost.Visible = true;
                BtnTargetHost.Size = new Size(256, 28);
                BtnTargetBox.Enabled = true;
                BtnKindBadge.Text = "MACRO";
            }
            else
            {
                BtnTargetLbl.Text = isBuiltin ? "Destino (integrado)" : "Destino (.exe o URL)";
                BtnConfigureFree.Visible = false;
                BtnTargetHost.Visible = true;
                BtnTargetHost.Size = new Size(176, 28);
                BtnBrowse.Visible = true;
                BtnTargetBox.Enabled = !isBuiltin;
                BtnBrowse.Enabled = !isBuiltin;
                BtnKindBadge.Text = isBuiltin ? "INTEGRADO" : ((BtnKindCombo.SelectedIndex == 2) ? "WEB" : "PROGRAMA");
            }
        }

        private void UpdateColorSwatchPreview()
        {
            if (BtnColorSwatch == null) return;
            int idx = SelectedBtnIndex;
            Color fill = Palette.Elevated;
            if (idx >= 0 && idx < WorkingButtons.Count && !string.IsNullOrEmpty(WorkingButtons[idx].Color))
            {
                fill = UiPalette.TryParseHexColor(WorkingButtons[idx].Color, Palette.Elevated);
            }
            BtnColorSwatch.FillColor = fill;
            BtnColorSwatch.BackColor = fill;
            BtnColorSwatch.BorderColor = Palette.BorderControl;
            BtnColorSwatch.CornerRadius = Palette.ControlRadius;
            BtnColorSwatch.Invalidate();
        }

        private void OnColorHexChanged()
        {
            if (SuppressBtnEdit) return;
            int idx = SelectedBtnIndex;
            if (idx < 0 || idx >= WorkingButtons.Count) return;

            string raw = (BtnColorHexBox.Text ?? "").Trim();
            if (raw.Length == 0)
            {
                if (!string.IsNullOrEmpty(WorkingButtons[idx].Color))
                {
                    WorkingButtons[idx].Color = "";
                    UpdateColorSwatchPreview();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    UpdateDeckCountText("Color quitado");
                }
                return;
            }

            string normalized = raw.StartsWith("#") ? raw : ("#" + raw);
            if (normalized.Length == 7)
            {
                Color parsed = UiPalette.TryParseHexColor(normalized, Color.Empty);
                if (!parsed.IsEmpty)
                {
                    string hex = UiPalette.ToHex(parsed);
                    if (!string.Equals(WorkingButtons[idx].Color, hex, StringComparison.OrdinalIgnoreCase))
                    {
                        WorkingButtons[idx].Color = hex;
                        UpdateColorSwatchPreview();
                        SetDeckDirty(true);
                        SyncDeckCanvas();
                        UpdateDeckCountText("Color actualizado: " + hex);
                    }
                }
            }
        }

        private void PickButtonColor()
        {
            int idx = SelectedBtnIndex;
            if (idx < 0 || idx >= WorkingButtons.Count) return;

            using (ColorDialog cd = new ColorDialog())
            {
                cd.FullOpen = true;
                cd.Color = UiPalette.TryParseHexColor(WorkingButtons[idx].Color, Palette.Accent);
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    string hex = UiPalette.ToHex(cd.Color);
                    WorkingButtons[idx].Color = hex;
                    SuppressBtnEdit = true;
                    try { BtnColorHexBox.Text = hex; }
                    finally { SuppressBtnEdit = false; }
                    UpdateColorSwatchPreview();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    UpdateDeckCountText("Color actualizado: " + hex);
                }
            }
        }

        private void ClearButtonColor()
        {
            int idx = SelectedBtnIndex;
            if (idx < 0 || idx >= WorkingButtons.Count) return;
            WorkingButtons[idx].Color = "";
            SuppressBtnEdit = true;
            try { BtnColorHexBox.Text = ""; }
            finally { SuppressBtnEdit = false; }
            UpdateColorSwatchPreview();
            SetDeckDirty(true);
            SyncDeckCanvas();
            UpdateDeckCountText("Color quitado");
        }

        private void ApplyEditorToSelected()
        {
            ApplyEditorToSelected(false);
        }

        private void ApplyEditorToSelected(bool debounceIconRefresh)
        {
            if (SuppressBtnEdit) return;
            int idx = SelectedBtnIndex;
            if (idx < 0 || idx >= WorkingButtons.Count) return;

            AppConfig.CustomButtonConfig b = WorkingButtons[idx];
            int kIdx = BtnKindCombo.SelectedIndex;
            bool wasBuiltin = string.Equals(b.Kind, "builtin", StringComparison.OrdinalIgnoreCase);
            bool wasFree = string.Equals(b.Kind, "free", StringComparison.OrdinalIgnoreCase) || (b.Id != null && b.Id.StartsWith("free_", StringComparison.OrdinalIgnoreCase));

            if (kIdx == 0 && !wasBuiltin)
            {
                int prevIdx = 1;
                if (string.Equals(b.Kind, "macro", StringComparison.OrdinalIgnoreCase)) prevIdx = 4;
                else if (string.Equals(b.Kind, "free", StringComparison.OrdinalIgnoreCase)) prevIdx = 3;
                else if (string.Equals(b.Kind, "url", StringComparison.OrdinalIgnoreCase)) prevIdx = 2;
                else if (string.Equals(b.Kind, "app", StringComparison.OrdinalIgnoreCase)) prevIdx = 1;
                SuppressBtnEdit = true;
                try { BtnKindCombo.SelectedIndex = prevIdx; }
                finally { SuppressBtnEdit = false; }
                UpdateDeckCountText("Usá 'Reemplazar' para elegir un botón integrado");
                return;
            }

            string prevId = b.Id ?? "";
            string prevKind = b.Kind ?? "";
            string prevIcon = b.Icon ?? "";
            string prevTarget = b.Target ?? "";

            b.Enabled = BtnEnabledToggle.Checked;
            b.CollapsedOnly = false;
            b.Label = BtnLabelBox.Text.Trim();
            b.Icon = BtnIconBox.Text.Trim();

            bool iconMutated = false;
            bool targetMutated = false;
            if (kIdx == 0)
            {
                UpdateSlotEditorMode(true, false, false);
            }
            else if (kIdx == 4)
            {
                if (wasBuiltin || wasFree) b.Id = "macro_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                b.Kind = "macro";
                b.Target = BtnTargetBox.Text.Trim().ToUpperInvariant();
                if (wasBuiltin || wasFree || string.IsNullOrEmpty(b.Icon) || string.Equals(b.Icon, "free", StringComparison.OrdinalIgnoreCase))
                {
                    b.Icon = "macro";
                    iconMutated = true;
                }
                UpdateSlotEditorMode(false, false, true);
            }
            else if (kIdx == 3)
            {
                if (wasBuiltin) b.Id = "free_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                b.Kind = "free";
                b.Icon = "free";
                b.Target = "";
                iconMutated = true;
                targetMutated = true;
                UpdateSlotEditorMode(false, true, false);
            }
            else
            {
                if (wasBuiltin || wasFree) b.Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                b.Kind = (kIdx == 2) ? "url" : "app";
                b.Target = BtnTargetBox.Text.Trim();
                if (wasBuiltin || wasFree || string.Equals(b.Icon, "free", StringComparison.OrdinalIgnoreCase) || string.Equals(b.Icon, "macro", StringComparison.OrdinalIgnoreCase))
                {
                    b.Icon = "";
                    iconMutated = true;
                }
                UpdateSlotEditorMode(false, false, false);
            }

            if ((iconMutated && !string.Equals(BtnIconBox.Text, b.Icon ?? "", StringComparison.Ordinal))
                || (targetMutated && !string.Equals(BtnTargetBox.Text, b.Target ?? "", StringComparison.Ordinal)))
            {
                SuppressBtnEdit = true;
                try
                {
                    if (iconMutated && !string.Equals(BtnIconBox.Text, b.Icon ?? "", StringComparison.Ordinal))
                    {
                        BtnIconBox.Text = b.Icon ?? "";
                    }
                    if (targetMutated && !string.Equals(BtnTargetBox.Text, b.Target ?? "", StringComparison.Ordinal))
                    {
                        BtnTargetBox.Text = b.Target ?? "";
                    }
                }
                finally { SuppressBtnEdit = false; }
            }

            int mIdx = BtnMonitorCombo.SelectedIndex;
            b.Monitor = (mIdx == 1) ? "primary" : ((mIdx == 2) ? "secondary" : "auto");

            bool iconKeyChanged =
                !string.Equals(prevId, b.Id ?? "", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(prevKind, b.Kind ?? "", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(prevIcon, b.Icon ?? "", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(prevTarget, b.Target ?? "", StringComparison.OrdinalIgnoreCase);

            SetDeckDirty(true);
            if (debounceIconRefresh && iconKeyChanged && IconRefreshTimer != null)
            {
                if (DeckCanvas != null) DeckCanvas.RemoveIconCacheKey(prevId, prevIcon, prevTarget, prevKind);
                IconRefreshTimer.Stop();
                IconRefreshTimer.Start();
            }
            else
            {
                if (iconKeyChanged && DeckCanvas != null)
                {
                    DeckCanvas.InvalidateIconCacheKey(prevId, prevIcon, prevTarget, prevKind);
                }
                if (IconRefreshTimer != null) IconRefreshTimer.Stop();
                SyncDeckCanvas();
            }
            UpdateDeckCountText("Cambios sin guardar");
        }

        private void ReplaceSelectedButton()
        {
            if (SelectedBtnIndex < 0 || SelectedBtnIndex >= WorkingButtons.Count) return;
            ApplyPresetDialogResult(SelectedBtnIndex);
        }

        private void AddCustomButton()
        {
            ApplyPresetDialogResult(-1);
        }

        private void ApplyPresetDialogResult(int replaceIdx)
        {
            bool isReplace = (replaceIdx >= 0 && replaceIdx < WorkingButtons.Count);
            using (AddButtonPresetDialog dlg = new AddButtonPresetDialog(Palette))
            {
                dlg.Text = isReplace ? "Reemplazar botón" : "Agregar botón a la Botonera";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                if (dlg.CreateMacro)
                {
                    string id = "macro_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    AppConfig.CustomButtonConfig b = new AppConfig.CustomButtonConfig(id, "Macro", "macro", "CTRL+ALT+F10", true, "macro", "auto", "");
                    SelectedBtnIndex = isReplace ? replaceIdx : WorkingButtons.Count;
                    if (isReplace) WorkingButtons[replaceIdx] = b;
                    else WorkingButtons.Add(b);
                    if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    LoadSelectedButtonIntoEditor();
                    UpdateDeckCountText(isReplace ? "Macro lista" : "Macro creada");
                    BtnTargetBox.Focus();
                    BtnTargetBox.SelectAll();
                    return;
                }

                if (dlg.CreateFromScratch)
                {
                    string id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    AppConfig.CustomButtonConfig b = new AppConfig.CustomButtonConfig(id, "Nuevo acceso", "app", "", true, "", "auto", "");
                    SelectedBtnIndex = isReplace ? replaceIdx : WorkingButtons.Count;
                    if (isReplace) WorkingButtons[replaceIdx] = b;
                    else WorkingButtons.Add(b);
                    if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    LoadSelectedButtonIntoEditor();
                    UpdateDeckCountText("Completá ruta o URL");
                    BtnLabelBox.Focus();
                    BtnLabelBox.SelectAll();
                    return;
                }

                ButtonPreset preset = dlg.SelectedPreset;
                if (preset == null) return;

                if (string.Equals(preset.Kind, "free", StringComparison.OrdinalIgnoreCase))
                {
                    string freeId;
                    if (isReplace && WorkingButtons[replaceIdx].Id != null && WorkingButtons[replaceIdx].Id.StartsWith("free", StringComparison.OrdinalIgnoreCase))
                    {
                        freeId = WorkingButtons[replaceIdx].Id;
                    }
                    else
                    {
                        freeId = "free_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    }
                    AppConfig.CustomButtonConfig b = new AppConfig.CustomButtonConfig(freeId, "Libre", "free", "", true, "free", "auto", "");
                    SelectedBtnIndex = isReplace ? replaceIdx : WorkingButtons.Count;
                    if (isReplace) WorkingButtons[replaceIdx] = b;
                    else WorkingButtons.Add(b);
                    if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    LoadSelectedButtonIntoEditor();
                    UpdateDeckCountText(isReplace ? "Espacio libre" : "Espacio libre agregado");
                    return;
                }

                if (string.Equals(preset.Kind, "builtin", StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < WorkingButtons.Count; i++)
                    {
                        if ((!isReplace || i != replaceIdx) && string.Equals(WorkingButtons[i].Id, preset.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            WorkingButtons[i].Enabled = true;
                            SelectedBtnIndex = i;
                            SetDeckDirty(true);
                            SyncDeckCanvas();
                            LoadSelectedButtonIntoEditor();
                            UpdateDeckCountText("'" + preset.Label + "' ya existía (habilitado)");
                            return;
                        }
                    }
                    AppConfig.CustomButtonConfig b = new AppConfig.CustomButtonConfig(
                        preset.Id, preset.Label, "builtin", "", true, preset.Icon, "auto", "");
                    SelectedBtnIndex = isReplace ? replaceIdx : WorkingButtons.Count;
                    if (isReplace) WorkingButtons[replaceIdx] = b;
                    else WorkingButtons.Add(b);
                    if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    LoadSelectedButtonIntoEditor();
                    UpdateDeckCountText(isReplace ? "Botón reemplazado" : "Botón agregado");
                }
                else
                {
                    string newId = preset.Id;
                    bool exists = false;
                    for (int i = 0; i < WorkingButtons.Count; i++)
                    {
                        if ((!isReplace || i != replaceIdx) && string.Equals(WorkingButtons[i].Id, newId, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (exists)
                    {
                        newId = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    }
                    AppConfig.CustomButtonConfig b = new AppConfig.CustomButtonConfig(
                        newId, preset.Label, preset.Kind, preset.Target, true, preset.Icon, "auto", "");
                    SelectedBtnIndex = isReplace ? replaceIdx : WorkingButtons.Count;
                    if (isReplace) WorkingButtons[replaceIdx] = b;
                    else WorkingButtons.Add(b);
                    if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    LoadSelectedButtonIntoEditor();
                    UpdateDeckCountText(isReplace ? "Botón reemplazado" : "Botón agregado");
                }
            }
        }

        private void DeleteSelectedButton()
        {
            int idx = SelectedBtnIndex;
            if (idx < 0 || idx >= WorkingButtons.Count) return;
            string name = string.IsNullOrEmpty(WorkingButtons[idx].Label) ? WorkingButtons[idx].Id : WorkingButtons[idx].Label;
            DialogResult res = MessageBox.Show(
                this,
                "¿Eliminar el botón '" + name + "' de la botonera?",
                "Eliminar botón",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (res != DialogResult.Yes) return;
            WorkingButtons.RemoveAt(idx);
            SelectedBtnIndex = (WorkingButtons.Count == 0) ? -1 : Math.Min(idx, WorkingButtons.Count - 1);
            if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
            SetDeckDirty(true);
            SyncDeckCanvas();
            LoadSelectedButtonIntoEditor();
            UpdateDeckCountText("Botón eliminado");
        }

        private void BrowseButtonTarget()
        {
            int idx = SelectedBtnIndex;
            if (idx < 0 || idx >= WorkingButtons.Count) return;
            AppConfig.CustomButtonConfig b = WorkingButtons[idx];
            if (string.Equals(b.Kind, "builtin", StringComparison.OrdinalIgnoreCase)) return;

            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Seleccionar ejecutable";
                ofd.Filter = "Aplicaciones (*.exe)|*.exe|Todos los archivos (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    SuppressBtnEdit = true;
                    try
                    {
                        if (string.Equals(b.Kind, "free", StringComparison.OrdinalIgnoreCase) || (b.Id != null && b.Id.StartsWith("free_", StringComparison.OrdinalIgnoreCase)))
                        {
                            b.Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                        }
                        BtnKindCombo.SelectedIndex = 1;
                        b.Kind = "app";
                        BtnTargetBox.Text = ofd.FileName;
                        b.Target = ofd.FileName;
                        if (string.Equals(b.Icon, "web", StringComparison.OrdinalIgnoreCase) || string.Equals(b.Icon, "free", StringComparison.OrdinalIgnoreCase) || string.Equals(b.Icon, "macro", StringComparison.OrdinalIgnoreCase))
                        {
                            b.Icon = "";
                            BtnIconBox.Text = "";
                        }
                        if (b.Label == "Nuevo acceso" || b.Label == "Nuevo botón" || string.IsNullOrEmpty(b.Label))
                        {
                            string name = Path.GetFileNameWithoutExtension(ofd.FileName);
                            BtnLabelBox.Text = name;
                            b.Label = name;
                        }
                        UpdateSlotEditorMode(false, false, false);
                    }
                    finally { SuppressBtnEdit = false; }
                    if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
                    SetDeckDirty(true);
                    SyncDeckCanvas();
                    UpdateDeckCountText("Ejecutable asignado");
                }
            }
        }

        private void RestoreDefaultButtons()
        {
            DialogResult res = MessageBox.Show(
                this,
                "¿Restaurar los botones predeterminados de la botonera? Se quitarán los botones personalizados.",
                "Restaurar botonera",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (res != DialogResult.Yes) return;
            AppConfig.ResetDefaultButtons();
            AppConfig.Save(Program.BaseDir);
            Program.InvalidateStatsCache();
            LoadButtonsFromConfig();
            UpdateDeckCountText("Predeterminados restaurados");
        }

        private static bool HasSupportedUrlScheme(string target)
        {
            if (string.IsNullOrEmpty(target)) return false;
            if (target.IndexOf("://", StringComparison.Ordinal) >= 0) return true;
            if (target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return true;
            if (target.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase)) return true;
            if (target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private bool SaveButtonsToConfig()
        {
            if (WorkingButtons.Count == 0)
            {
                UpdateDeckCountText("Debe haber al menos 1 botón en la botonera");
                return false;
            }
            for (int i = 0; i < WorkingButtons.Count; i++)
            {
                AppConfig.CustomButtonConfig b = WorkingButtons[i];
                string kind = (b.Kind ?? "builtin").Trim().ToLowerInvariant();
                string label = string.IsNullOrEmpty(b.Label) ? b.Id : b.Label;
                string target = (b.Target ?? "").Trim();
                if (kind == "app" || kind == "url" || kind == "macro")
                {
                    if (string.IsNullOrEmpty(target))
                    {
                        SelectedBtnIndex = i;
                        SyncDeckCanvas();
                        LoadSelectedButtonIntoEditor();
                        UpdateDeckCountText("Falta destino en '" + label + "'");
                        MessageBox.Show(
                            this,
                            "El botón '" + label + "' (tipo " + kind + ") no tiene destino/atajo configurado. Completalo antes de guardar.",
                            "Destino vacío",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning
                        );
                        BtnTargetBox.Focus();
                        return false;
                    }
                    if (kind == "url" && !HasSupportedUrlScheme(target))
                    {
                        target = "https://" + target;
                    }
                    b.Target = target;
                }
            }

            List<AppConfig.CustomButtonConfig> toSave = new List<AppConfig.CustomButtonConfig>(WorkingButtons.Count);
            for (int i = 0; i < WorkingButtons.Count; i++)
            {
                AppConfig.CustomButtonConfig b = WorkingButtons[i];
                if (string.IsNullOrEmpty(b.Label)) b.Label = b.Id;
                toSave.Add(b.Clone());
            }
            AppConfig.SetCustomButtons(toSave);
            if (AppConfig.Save(Program.BaseDir))
            {
                if (IconRefreshTimer != null) IconRefreshTimer.Stop();
                Program.InvalidateStatsCache();
                if (DeckCanvas != null) DeckCanvas.InvalidateIconCache();
                SetDeckDirty(false);
                SyncDeckCanvas();
                LoadSelectedButtonIntoEditor();
                UpdateDeckCountText("Botonera guardada");
                return true;
            }
            UpdateDeckCountText("Error al guardar la botonera en disco");
            return false;
        }

        private static string GetStremioAudioDeviceLabel()
        {
            return string.IsNullOrEmpty(AppConfig.StremioAudioDevice) ? "Altavoces 2.1" : AppConfig.StremioAudioDevice;
        }

        private void UpdateRulesSectionSummary(string extraFeedback)
        {
            if (RulesSection == null) return;
            int active = 0;
            if (AppConfig.StremioAutoAudio) active++;
            if (AppConfig.StremioMonitor2Fullscreen) active++;
            if (AppConfig.SwgohHideEaApp) active++;
            string summary = active + "/3 activas";
            if (!string.IsNullOrEmpty(extraFeedback))
            {
                summary = extraFeedback + " · " + summary;
            }
            else if (active == 3)
            {
                summary = "3/3 activas · Stremio audio/mon2, SWGoH EA";
            }
            else if (active == 0)
            {
                summary = "Desactivadas";
            }
            RulesSection.SummaryText = summary;
        }

        private void LoadRulesFromConfig()
        {
            if (RuleStremioAudioToggle == null) return;
            SuppressRuleEvents = true;
            try
            {
                RuleStremioAudioToggle.LabelText = "Stremio: cambiar audio a " + GetStremioAudioDeviceLabel() + " al abrir y restaurar al cerrar";
                RuleStremioAudioToggle.SetCheckedSilent(AppConfig.StremioAutoAudio);
                RuleStremioMon2Toggle.SetCheckedSilent(AppConfig.StremioMonitor2Fullscreen);
                RuleSwgohEaToggle.SetCheckedSilent(AppConfig.SwgohHideEaApp);
                UpdateRulesSectionSummary("");
            }
            finally { SuppressRuleEvents = false; }
        }

        private void SaveRules(string msg)
        {
            AppConfig.Save(Program.BaseDir);
            Program.InvalidateStatsCache();
            LoadRulesFromConfig();
            UpdateRulesSectionSummary(msg);
        }

        // ==================== VIEW 2: CLIMA Y FÚTBOL ====================
        private void BuildViewWeatherAndFootball(Panel panel)
        {
            WfPageTitleLbl = new Label();
            WfPageTitleLbl.Text = "Clima y Fútbol";
            WfPageTitleLbl.Font = DisplayFont;
            WfPageTitleLbl.Location = new Point(20, 14);
            WfPageTitleLbl.AutoSize = true;
            panel.Controls.Add(WfPageTitleLbl);
            BodyLabels.Add(WfPageTitleLbl);

            WfPageSubLbl = MakeMutedLabel(
                panel,
                "Ubicación del clima, equipos destacados y alertas automáticas de partido.",
                20, 41, 420, 18
            );
            WfPageSubLbl.Font = MetaFont;

            BuildDirtyBar(
                panel,
                out WfDirtyBar,
                out WfDirtyLbl,
                out WfDiscardBtn,
                out WfSaveBtn,
                delegate { DiscardWeatherFootballChanges(); },
                delegate { SaveWeatherAndFootballToConfig(); }
            );

            WfPageDivider = new Panel();
            WfPageDivider.Location = new Point(20, 62);
            WfPageDivider.Size = new Size(740, 1);
            panel.Controls.Add(WfPageDivider);
            DividerPanels.Add(WfPageDivider);

            // Clima card (compact 114px with side-by-side search + results combo)
            WeatherCard = MakeCard(panel, 20, 74, 740, 114, "Clima — Ciudad", false);
            WeatherFeedbackLbl = MakeMutedLabel(WeatherCard, "", 320, 14, 400, 18);
            WeatherFeedbackLbl.TextAlign = ContentAlignment.MiddleRight;

            WeatherAutoToggle = MakeFlatToggle(WeatherCard, "Detectar ciudad automáticamente por IP", 20, 40, 440, 24);
            WeatherAutoToggle.CheckedChanged += delegate
            {
                if (SuppressWeatherEvents) return;
                bool manual = !WeatherAutoToggle.Checked;
                CitySearchBox.Enabled = manual;
                CitySearchBtn.Enabled = manual;
                CityResultsCombo.Enabled = manual;
                SetWeatherFootballDirty(true);
            };

            CitySearchBox = new TextBox();
            CitySearchBox.BorderStyle = BorderStyle.None;
            CitySearchBox.Font = BodyFont;
            CitySearchBox.Text = AppConfig.WeatherCity;
            CitySearchBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    TriggerCitySearch();
                }
            };
            LastCitySearchQuery = AppConfig.WeatherCity ?? "";
            CitySearchHost = MakeInputHost(WeatherCard, CitySearchBox, 20, 68, 250, 30);

            CitySearchBtn = MakeFlatButton(WeatherCard, "Buscar", 278, 68, 76, 30, "secondary");
            CitySearchBtn.Click += delegate { TriggerCitySearch(); };

            CityResultsCombo = new DarkComboBox();
            CityResultsCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            CityResultsCombo.Location = new Point(366, 69);
            CityResultsCombo.Size = new Size(354, 28);
            AttachDarkCombo(CityResultsCombo);
            CityResultsCombo.SelectedIndexChanged += delegate
            {
                if (SuppressCitySelectEvent) return;
                WidgetManager.CityOption opt = CityResultsCombo.SelectedItem as WidgetManager.CityOption;
                if (opt != null)
                {
                    SelectedCityName = opt.Name;
                    SelectedCityLat = opt.Lat;
                    SelectedCityLon = opt.Lon;
                    WeatherAutoToggle.SetCheckedSilent(false);
                    CitySearchBox.Enabled = true;
                    CitySearchBtn.Enabled = true;
                    CityResultsCombo.Enabled = true;
                    SetWeatherFootballDirty(true);
                }
            };
            WeatherCard.Controls.Add(CityResultsCombo);

            // Collapsible Section A: Fútbol — Los más grandes (expanded by default)
            FootballTeamsSection = MakeCollapsibleSection(panel, "Fútbol — Los más grandes", "", 166, true);
            FootballTeamsSection.ExpandedChanged += delegate
            {
                if (FootballTeamsSection.Expanded && panel.ClientSize.Height < 632 && FootballRulesSection != null && FootballRulesSection.Expanded)
                {
                    FootballRulesSection.SetExpandedSilent(false);
                }
                LayoutWeatherFootballView(panel);
            };

            TeamsWrap = new Panel();
            TeamsWrap.Location = new Point(16, 10);
            TeamsWrap.Size = new Size(700, 100);
            TeamsWrap.Padding = new Padding(1);
            FootballTeamsSection.BodyPanel.Controls.Add(TeamsWrap);
            InputBorders.Add(TeamsWrap);

            TeamsCheckedList = new CheckedListBox();
            TeamsCheckedList.CheckOnClick = true;
            TeamsCheckedList.MultiColumn = true;
            TeamsCheckedList.ColumnWidth = 220;
            TeamsCheckedList.BorderStyle = BorderStyle.None;
            TeamsCheckedList.Font = BodyFont;
            TeamsCheckedList.Dock = DockStyle.Fill;
            TeamsCheckedList.ItemCheck += delegate
            {
                if (SuppressTeamsEvents) return;
                SetWeatherFootballDirty(true);
                if (this.IsHandleCreated && !this.IsDisposed)
                {
                    try { this.BeginInvoke(new MethodInvoker(UpdateFootballSectionSummaries)); } catch { }
                }
            };
            TeamsWrap.Controls.Add(TeamsCheckedList);

            ExtraTeamsLbl = MakeMutedLabel(FootballTeamsSection.BodyPanel, "Otros equipos favoritos (separados por coma):", 16, 116, 500, 16);
            ExtraTeamsBox = new TextBox();
            ExtraTeamsBox.BorderStyle = BorderStyle.None;
            ExtraTeamsBox.Font = BodyFont;
            ExtraTeamsBox.TextChanged += delegate
            {
                if (SuppressTeamsEvents) return;
                SetWeatherFootballDirty(true);
                UpdateFootballSectionSummaries();
            };
            ExtraTeamsHost = MakeInputHost(FootballTeamsSection.BodyPanel, ExtraTeamsBox, 16, 133, 700, 26);

            // Collapsible Section B: Reglas de Los más grandes (collapsed by default, 2-column grid of 10 toggles)
            FootballRulesSection = MakeCollapsibleSection(panel, "Reglas y alertas de Los más grandes", "", 166, false);
            FootballRulesSection.ExpandedChanged += delegate
            {
                if (FootballRulesSection.Expanded && panel.ClientSize.Height < 632 && FootballTeamsSection != null && FootballTeamsSection.Expanded)
                {
                    FootballTeamsSection.SetExpandedSilent(false);
                }
                LayoutWeatherFootballView(panel);
            };

            FootballRulesHintLbl = MakeMutedLabel(
                FootballRulesSection.BodyPanel,
                "Se aplican automáticamente a todos los equipos seleccionados en Los más grandes.",
                16, 8, 680, 16
            );

            FavAutoAlertsToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Seguir partidos automáticamente", 16, 28, 320, 24);
            FavAlertGoalsToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Notificar goles (banner y festejo)", 16, 55, 320, 24);
            FavAlertKickoffToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Inicio, 2° tiempo, alargue y penales", 16, 82, 320, 24);
            FavAlertRedCardsToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Notificar tarjetas rojas", 16, 109, 320, 24);
            FavAlertYellowCardsToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Notificar tarjetas amarillas", 16, 136, 320, 24);

            FavFinalOverlayToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Tarjeta de resultado final", 360, 28, 320, 24);
            FavChampionOverlayToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Festejo especial de campeón", 360, 55, 320, 24);
            FavGoalJumpScreenToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Saltar a pantalla Fútbol en gol", 360, 82, 320, 24);
            FavAlertVibrationToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Vibrar celular en alertas", 360, 109, 320, 24);
            AutoStadiumToggle = MakeFlatToggle(FootballRulesSection.BodyPanel, "Auto-activar Modo Estadio en vivo", 360, 136, 320, 24);

            if (SharedToolTip != null)
            {
                SharedToolTip.SetToolTip(FavAutoAlertsToggle, "Seguir partidos automáticamente (activar alertas en cada partido)");
                SharedToolTip.SetToolTip(FavAlertGoalsToggle, "Notificar goles con banner y festejo del equipo");
                SharedToolTip.SetToolTip(FavAlertKickoffToggle, "Notificar inicio de partido, 2° tiempo, suplementario y penales");
                SharedToolTip.SetToolTip(FavFinalOverlayToggle, "Mostrar tarjeta de resultado final al terminar el partido");
                SharedToolTip.SetToolTip(FavChampionOverlayToggle, "Mostrar festejo especial de campeón al ganar una final");
                SharedToolTip.SetToolTip(FavGoalJumpScreenToggle, "Saltar automáticamente a la pantalla Fútbol al haber gol");
                SharedToolTip.SetToolTip(AutoStadiumToggle, "Auto-activar Modo Estadio al iniciar un partido en vivo");
            }

            FootballRuleToggles = new FlatToggle[]
            {
                FavAutoAlertsToggle,
                FavAlertGoalsToggle,
                FavAlertKickoffToggle,
                FavAlertRedCardsToggle,
                FavAlertYellowCardsToggle,
                FavFinalOverlayToggle,
                FavChampionOverlayToggle,
                FavGoalJumpScreenToggle,
                FavAlertVibrationToggle,
                AutoStadiumToggle
            };
            for (int i = 0; i < FootballRuleToggles.Length; i++)
            {
                FootballRuleToggles[i].CheckedChanged += delegate
                {
                    if (SuppressTeamsEvents) return;
                    SetWeatherFootballDirty(true);
                    UpdateFootballSectionSummaries();
                };
            }

            panel.Resize += delegate { LayoutWeatherFootballView(panel); };
            LayoutWeatherFootballView(panel);
        }

        private void UpdateFootballSectionSummaries()
        {
            if (FootballTeamsSection != null && TeamsCheckedList != null)
            {
                int count = TeamsCheckedList.CheckedItems.Count;
                string extraRaw = (ExtraTeamsBox != null) ? (ExtraTeamsBox.Text ?? "") : "";
                if (extraRaw.Trim().Length > 0)
                {
                    count += extraRaw.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Length;
                }
                FootballTeamsSection.SummaryText = count + " equipo" + (count == 1 ? "" : "s") + " seleccionado" + (count == 1 ? "" : "s");
            }
            if (FootballRulesSection != null && FootballRuleToggles != null)
            {
                int activeRules = 0;
                for (int i = 0; i < FootballRuleToggles.Length; i++)
                {
                    if (FootballRuleToggles[i] != null && FootballRuleToggles[i].Checked) activeRules++;
                }
                bool stadium = (AutoStadiumToggle != null && AutoStadiumToggle.Checked);
                FootballRulesSection.SummaryText = activeRules + "/10 activas · Estadio " + (stadium ? "auto" : "manual");
            }
        }

        private void LayoutWeatherFootballView(Panel panel)
        {
            if (WeatherCard == null || FootballTeamsSection == null || FootballRulesSection == null) return;
            if (panel.ClientSize.Height > 0 && panel.ClientSize.Height < 638 && FootballTeamsSection.Expanded && FootballRulesSection.Expanded)
            {
                FootballRulesSection.SetExpandedSilent(false);
            }
            int pad = 20;
            int sx = panel.AutoScrollPosition.X;
            int sy = panel.AutoScrollPosition.Y;
            int contentW = Math.Max(640, Math.Min(860, panel.ClientSize.Width - pad * 2));
            panel.SuspendLayout();
            try
            {
                WfPageTitleLbl.Location = new Point(pad + sx, 8 + sy);
                WfDirtyBar.Location = new Point(pad + sx + contentW - WfDirtyBar.Width, 14 + sy);
                int subY = Math.Max(42, 8 + WfPageTitleLbl.PreferredHeight + 1);
                WfPageSubLbl.SetBounds(pad + sx, subY + sy, Math.Max(220, contentW - WfDirtyBar.Width - 12), 18);
                int divY = subY + 21;
                WfPageDivider.SetBounds(pad + sx, divY + sy, contentW, 1);

                int innerW = contentW - 40;
                int weatherY = divY + 10;
                WeatherCard.SetBounds(pad + sx, weatherY + sy, contentW, 114);
                WeatherFeedbackLbl.SetBounds(Math.Max(220, contentW - 400), 14, 380, 18);
                int leftHalfW = Math.Max(260, (innerW - 12) / 2);
                int searchBtnW = 76;
                CitySearchHost.SetBounds(20, 70, leftHalfW - searchBtnW - 6, 30);
                CitySearchBtn.SetBounds(20 + leftHalfW - searchBtnW, 70, searchBtnW, 30);
                int rightX = 20 + leftHalfW + 12;
                CityResultsCombo.SetBounds(rightX, 71, innerW - leftHalfW - 12, 28);

                int secInnerW = contentW - 34;
                int teamsY = weatherY + 114 + 10;
                int teamsH = FootballTeamsSection.GetPreferredHeight();
                FootballTeamsSection.SetBounds(pad + sx, teamsY + sy, contentW, teamsH);
                TeamsWrap.SetBounds(16, 10, secInnerW, 100);
                TeamsCheckedList.ColumnWidth = Math.Max(155, (secInnerW - 12) / 3);
                ExtraTeamsLbl.SetBounds(16, 116, secInnerW, 16);
                ExtraTeamsHost.SetBounds(16, 133, secInnerW, 26);

                int rulesY = teamsY + teamsH + 10;
                int rulesH = FootballRulesSection.GetPreferredHeight();
                FootballRulesSection.SetBounds(pad + sx, rulesY + sy, contentW, rulesH);
                FootballRulesHintLbl.SetBounds(16, 8, secInnerW, 16);
                if (FootballRuleToggles != null)
                {
                    int colGap = 16;
                    int colW = Math.Max(200, (secInnerW - colGap) / 2);
                    for (int i = 0; i < FootballRuleToggles.Length; i++)
                    {
                        if (FootballRuleToggles[i] == null) continue;
                        int col = (i < 5) ? 0 : 1;
                        int row = (i < 5) ? i : (i - 5);
                        int tx = 16 + col * (colW + colGap);
                        int ty = 28 + row * 27;
                        FootballRuleToggles[i].SetBounds(tx, ty, colW, 24);
                    }
                }
            }
            finally
            {
                panel.ResumeLayout(true);
            }
            SyncTabScrollReset(panel, FootballRulesSection.Bottom + 12);
        }

        private void TriggerCitySearch()
        {
            string q = CitySearchBox.Text.Trim();
            if (q.Length < 2)
            {
                WeatherFeedbackLbl.Text = "Escribí al menos 2 letras para buscar.";
                return;
            }
            int seq = ++CitySearchSeq;
            CitySearchBtn.Enabled = false;
            WeatherFeedbackLbl.Text = "Buscando '" + q + "'...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<WidgetManager.CityOption> results = null;
                string searchError = null;
                try
                {
                    results = WidgetManager.SearchCities(q);
                }
                catch (Exception ex)
                {
                    searchError = ex.Message;
                }
                if (results == null) results = new List<WidgetManager.CityOption>();
                if (this.IsDisposed || this.Disposing || !this.IsHandleCreated) return;
                try
                {
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        if (this.IsDisposed || this.Disposing || seq != CitySearchSeq) return;
                        CitySearchBtn.Enabled = !WeatherAutoToggle.Checked;
                        if (!string.IsNullOrEmpty(searchError))
                        {
                            WeatherFeedbackLbl.Text = "Error al buscar ciudad: " + searchError;
                            return;
                        }
                        CityResultsCombo.Items.Clear();
                        for (int i = 0; i < results.Count; i++) CityResultsCombo.Items.Add(results[i]);
                        if (results.Count > 0)
                        {
                            bool keepAuto = WeatherAutoToggle.Checked;
                            SuppressCitySelectEvent = true;
                            try { CityResultsCombo.SelectedIndex = 0; }
                            finally { SuppressCitySelectEvent = false; }

                            if (keepAuto)
                            {
                                WeatherFeedbackLbl.Text = results.Count + " resultados. Desactivá auto-ubicación para elegir.";
                            }
                            else
                            {
                                WidgetManager.CityOption first = results[0];
                                SelectedCityName = first.Name;
                                SelectedCityLat = first.Lat;
                                SelectedCityLon = first.Lon;
                                LastCitySearchQuery = q;
                                SetWeatherFootballDirty(true);
                                WeatherFeedbackLbl.Text = results.Count + " resultados. Elegí uno y guardá.";
                            }
                        }
                        else
                        {
                            if (!WeatherAutoToggle.Checked)
                            {
                                SelectedCityName = "";
                                SelectedCityLat = "";
                                SelectedCityLon = "";
                                LastCitySearchQuery = "";
                            }
                            WeatherFeedbackLbl.Text = "Sin resultados para '" + q + "'.";
                        }
                    }));
                }
                catch { }
            });
        }

        private void LoadTeamsUi()
        {
            if (TeamsCheckedList == null) return;
            SuppressWeatherEvents = true;
            SuppressTeamsEvents = true;
            try
            {
                if (WeatherAutoToggle != null)
                {
                    WeatherAutoToggle.SetCheckedSilent(AppConfig.WeatherAuto);
                    bool manual = !AppConfig.WeatherAuto;
                    CitySearchBox.Enabled = manual;
                    CitySearchBtn.Enabled = manual;
                    CityResultsCombo.Enabled = manual;
                    CitySearchBox.Text = AppConfig.WeatherCity ?? "";
                    SuppressCitySelectEvent = true;
                    try
                    {
                        if (CityResultsCombo != null) CityResultsCombo.Items.Clear();
                    }
                    finally { SuppressCitySelectEvent = false; }
                    SelectedCityName = AppConfig.WeatherCity ?? "";
                    SelectedCityLat = AppConfig.WeatherLat ?? "";
                    SelectedCityLon = AppConfig.WeatherLon ?? "";
                    LastCitySearchQuery = AppConfig.WeatherCity ?? "";
                    WeatherFeedbackLbl.Text = AppConfig.WeatherAuto
                        ? "Modo: Automático por IP"
                        : ("Guardada: " + AppConfig.WeatherCity);
                }

                string[] current = AppConfig.GetFavoriteTeamsList();
                TeamsCheckedList.Items.Clear();
                List<string> extras = new List<string>();

                for (int i = 0; i < PresetTeams.Length; i++)
                {
                    bool isChecked = false;
                    for (int j = 0; j < current.Length; j++)
                    {
                        if (string.Equals(PresetTeams[i], current[j], StringComparison.OrdinalIgnoreCase))
                        {
                            isChecked = true;
                            break;
                        }
                    }
                    TeamsCheckedList.Items.Add(PresetTeams[i], isChecked);
                }

                for (int j = 0; j < current.Length; j++)
                {
                    bool inPreset = false;
                    for (int i = 0; i < PresetTeams.Length; i++)
                    {
                        if (string.Equals(PresetTeams[i], current[j], StringComparison.OrdinalIgnoreCase))
                        {
                            inPreset = true;
                            break;
                        }
                    }
                    if (!inPreset) extras.Add(current[j]);
                }

                ExtraTeamsBox.Text = string.Join(", ", extras.ToArray());
                if (FavAutoAlertsToggle != null) FavAutoAlertsToggle.SetCheckedSilent(AppConfig.FavAutoAlerts);
                if (FavAlertGoalsToggle != null) FavAlertGoalsToggle.SetCheckedSilent(AppConfig.FavAlertGoals);
                if (FavAlertKickoffToggle != null) FavAlertKickoffToggle.SetCheckedSilent(AppConfig.FavAlertKickoff);
                if (FavAlertRedCardsToggle != null) FavAlertRedCardsToggle.SetCheckedSilent(AppConfig.FavAlertRedCards);
                if (FavAlertYellowCardsToggle != null) FavAlertYellowCardsToggle.SetCheckedSilent(AppConfig.FavAlertYellowCards);
                if (FavFinalOverlayToggle != null) FavFinalOverlayToggle.SetCheckedSilent(AppConfig.FavFinalOverlay);
                if (FavChampionOverlayToggle != null) FavChampionOverlayToggle.SetCheckedSilent(AppConfig.FavChampionOverlay);
                if (FavGoalJumpScreenToggle != null) FavGoalJumpScreenToggle.SetCheckedSilent(AppConfig.FavGoalJumpScreen);
                if (FavAlertVibrationToggle != null) FavAlertVibrationToggle.SetCheckedSilent(AppConfig.FavAlertVibration);
                if (AutoStadiumToggle != null) AutoStadiumToggle.SetCheckedSilent(AppConfig.AutoStadiumFavorites);
                UpdateFootballSectionSummaries();
            }
            finally
            {
                SuppressWeatherEvents = false;
                SuppressTeamsEvents = false;
            }
            SetWeatherFootballDirty(false);
        }

        private void DiscardWeatherFootballChanges()
        {
            LoadTeamsUi();
        }

        private bool SaveWeatherAndFootballToConfig()
        {
            if (!WeatherAutoToggle.Checked)
            {
                WidgetManager.CityOption opt = CityResultsCombo.SelectedItem as WidgetManager.CityOption;
                string typed = CitySearchBox.Text.Trim();
                bool matchesSelection =
                    !string.IsNullOrEmpty(typed) && (
                        string.Equals(typed, SelectedCityName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(typed, LastCitySearchQuery, StringComparison.OrdinalIgnoreCase) ||
                        (opt != null && (
                            string.Equals(typed, opt.Name, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(typed, opt.Display, StringComparison.OrdinalIgnoreCase)
                        ))
                    );
                if (!matchesSelection)
                {
                    WeatherFeedbackLbl.Text = "Buscá y elegí una ciudad antes de guardar.";
                    MessageBox.Show(
                        this,
                        "Escribiste una ciudad diferente o vacía. Presioná Enter o 'Buscar' primero y seleccioná un resultado de la lista antes de guardar.",
                        "Ciudad sin buscar",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                    CitySearchBox.Focus();
                    return false;
                }
                if (opt != null)
                {
                    SelectedCityName = opt.Name;
                    SelectedCityLat = opt.Lat;
                    SelectedCityLon = opt.Lon;
                }
                if (!string.IsNullOrEmpty(SelectedCityName))
                {
                    AppConfig.WeatherCity = SelectedCityName;
                    AppConfig.WeatherLat = SelectedCityLat;
                    AppConfig.WeatherLon = SelectedCityLon;
                    LastCitySearchQuery = SelectedCityName;
                }
            }
            AppConfig.WeatherAuto = WeatherAutoToggle.Checked;

            // Favorite teams
            List<string> selected = new List<string>();
            for (int i = 0; i < TeamsCheckedList.CheckedItems.Count; i++)
            {
                string name = TeamsCheckedList.CheckedItems[i].ToString().Trim();
                if (name.Length > 0) selected.Add(name);
            }
            string extraRaw = ExtraTeamsBox.Text ?? "";
            string[] extras = extraRaw.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < extras.Length; i++)
            {
                string name = extras[i].Trim();
                if (name.Length == 0) continue;
                bool dup = false;
                for (int j = 0; j < selected.Count; j++)
                {
                    if (string.Equals(selected[j], name, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                }
                if (!dup) selected.Add(name);
            }
            AppConfig.FavoriteTeams = string.Join(",", selected.ToArray());

            AppConfig.FavAutoAlerts = FavAutoAlertsToggle.Checked;
            AppConfig.FavAlertGoals = FavAlertGoalsToggle.Checked;
            AppConfig.FavAlertKickoff = FavAlertKickoffToggle.Checked;
            AppConfig.FavAlertRedCards = FavAlertRedCardsToggle.Checked;
            AppConfig.FavAlertYellowCards = FavAlertYellowCardsToggle.Checked;
            AppConfig.FavFinalOverlay = FavFinalOverlayToggle.Checked;
            AppConfig.FavChampionOverlay = FavChampionOverlayToggle.Checked;
            AppConfig.FavGoalJumpScreen = FavGoalJumpScreenToggle.Checked;
            AppConfig.FavAlertVibration = FavAlertVibrationToggle.Checked;
            AppConfig.AutoStadiumFavorites = AutoStadiumToggle.Checked;

            AppConfig.Save(Program.BaseDir);
            WidgetManager.ForceWeatherRefresh();
            Program.InvalidateStatsCache();

            LoadTeamsUi();
            WeatherFeedbackLbl.Text = AppConfig.WeatherAuto ? "Guardado: Automático por IP" : ("Guardado: " + AppConfig.WeatherCity);
            return true;
        }

        // ==================== VIEW 3: ALERTAS HW ====================
        private void BuildViewHwAlerts(Panel panel)
        {
            panel.AutoScroll = true;
            HwPageTitleLbl = new Label();
            HwPageTitleLbl.Text = "Alertas HW";
            HwPageTitleLbl.Font = DisplayFont;
            HwPageTitleLbl.Location = new Point(20, 14);
            HwPageTitleLbl.AutoSize = true;
            panel.Controls.Add(HwPageTitleLbl);
            BodyLabels.Add(HwPageTitleLbl);

            HwPageSubLbl = MakeMutedLabel(
                panel,
                "Avisos con vibración en el celular al superar límites de temperatura o espacio.",
                20, 41, 440, 18
            );
            HwPageSubLbl.Font = MetaFont;

            BuildDirtyBar(
                panel,
                out HwDirtyBar,
                out HwDirtyLbl,
                out HwDiscardBtn,
                out HwSaveBtn,
                delegate { DiscardHwAlertsChanges(); },
                delegate { SaveHwAlertsToConfig(); }
            );

            HwPageDivider = new Panel();
            HwPageDivider.Location = new Point(20, 62);
            HwPageDivider.Size = new Size(740, 1);
            panel.Controls.Add(HwPageDivider);
            DividerPanels.Add(HwPageDivider);

            // Card 1: Umbrales PC (3 columns side by side -> 188px tall)
            HwCard = MakeCard(panel, 20, 74, 740, 188, "Umbrales de alerta (PC)", false);

            HwTestAlertBtn = MakeFlatButton(HwCard, "Probar alerta en celular", 530, 10, 190, 30, "secondary");
            HwTestAlertBtn.Click += delegate
            {
                Program.TriggerRemoteHwTestAlert("\uD83D\uDD14 Alerta de prueba enviada desde Mando Desktop");
                if (HwAlertsFeedbackLbl != null)
                {
                    HwAlertsFeedbackLbl.Text = "Alerta de prueba enviada al celular (" + DateTime.Now.ToString("HH:mm:ss") + ").";
                }
            };

            HwAlertsEnabledToggle = MakeFlatToggle(HwCard, "Activar alertas de hardware en el celular", 20, 44, 520, 26);
            HwAlertsEnabledToggle.CheckedChanged += delegate
            {
                if (SuppressHwEvents) return;
                SyncHwAlertsEnabledState();
                SetHwAlertsDirty(true);
            };

            CpuTempLbl = MakeBodyLabel(HwCard, "CPU máxima (°C)", 20, 78);
            CpuTempInput = new NumericUpDown();
            CpuTempInput.Minimum = 50;
            CpuTempInput.Maximum = 110;
            CpuTempInput.BorderStyle = BorderStyle.None;
            CpuTempInput.Font = BodyFont;
            CpuTempInput.ValueChanged += delegate
            {
                if (SuppressHwEvents) return;
                SetHwAlertsDirty(true);
            };
            CpuTempHost = MakeInputHost(HwCard, CpuTempInput, 20, 98, 180, 28);

            GpuTempLbl = MakeBodyLabel(HwCard, "GPU máxima (°C)", 220, 78);
            GpuTempInput = new NumericUpDown();
            GpuTempInput.Minimum = 50;
            GpuTempInput.Maximum = 110;
            GpuTempInput.BorderStyle = BorderStyle.None;
            GpuTempInput.Font = BodyFont;
            GpuTempInput.ValueChanged += delegate
            {
                if (SuppressHwEvents) return;
                SetHwAlertsDirty(true);
            };
            GpuTempHost = MakeInputHost(HwCard, GpuTempInput, 220, 98, 180, 28);

            DiskLowLbl = MakeBodyLabel(HwCard, "Disco libre mínimo (GB)", 420, 78);
            DiskLowInput = new NumericUpDown();
            DiskLowInput.Minimum = 1;
            DiskLowInput.Maximum = 500;
            DiskLowInput.BorderStyle = BorderStyle.None;
            DiskLowInput.Font = BodyFont;
            DiskLowInput.ValueChanged += delegate
            {
                if (SuppressHwEvents) return;
                SetHwAlertsDirty(true);
            };
            DiskLowHost = MakeInputHost(HwCard, DiskLowInput, 420, 98, 180, 28);

            HwHelperLbl = MakeMutedLabel(
                HwCard,
                "Recomendado: CPU/GPU 80–85 °C · Disco 15–20 GB. Máximo 1 alerta cada 5 min por sensor.",
                20, 136, 700, 18
            );

            HwAlertsFeedbackLbl = MakeMutedLabel(HwCard, "", 20, 158, 700, 18);

            // Card 2: Batería celular (2 columns side by side -> 180px tall)
            BattTempCard = MakeCard(panel, 20, 274, 740, 180, "Temperatura de batería del celular", false);

            BattTempAlertsEnabledToggle = MakeFlatToggle(BattTempCard, "Activar alarmas de temperatura de batería", 20, 42, 520, 26);
            BattTempAlertsEnabledToggle.CheckedChanged += delegate
            {
                if (SuppressHwEvents) return;
                SyncHwAlertsEnabledState();
                SetHwAlertsDirty(true);
            };

            BattTempWarnLbl = MakeBodyLabel(BattTempCard, "Alerta leve (°C)", 20, 74);
            BattTempWarnInput = new NumericUpDown();
            BattTempWarnInput.Minimum = 35;
            BattTempWarnInput.Maximum = 55;
            BattTempWarnInput.BorderStyle = BorderStyle.None;
            BattTempWarnInput.Font = BodyFont;
            BattTempWarnInput.ValueChanged += delegate
            {
                if (SuppressHwEvents) return;
                SetHwAlertsDirty(true);
            };
            BattTempWarnHost = MakeInputHost(BattTempCard, BattTempWarnInput, 20, 94, 200, 28);

            BattTempCritLbl = MakeBodyLabel(BattTempCard, "Alerta peligrosa (°C)", 260, 74);
            BattTempCritInput = new NumericUpDown();
            BattTempCritInput.Minimum = 40;
            BattTempCritInput.Maximum = 60;
            BattTempCritInput.BorderStyle = BorderStyle.None;
            BattTempCritInput.Font = BodyFont;
            BattTempCritInput.ValueChanged += delegate
            {
                if (SuppressHwEvents) return;
                SetHwAlertsDirty(true);
            };
            BattTempCritHost = MakeInputHost(BattTempCard, BattTempCritInput, 260, 94, 200, 28);

            BattTempHelperLbl = MakeMutedLabel(
                BattTempCard,
                "Recomendado Li-poly (Mi A1): leve 40 °C · peligrosa 45 °C. Quedan fijas hasta cerrarlas.",
                20, 130, 700, 18
            );

            BattTempFeedbackLbl = MakeMutedLabel(BattTempCard, "", 20, 150, 700, 18);

            panel.Resize += delegate { LayoutHwAlertsView(panel); };
            LayoutHwAlertsView(panel);
        }

        private void LayoutHwAlertsView(Panel panel)
        {
            if (HwCard == null) return;
            int pad = 20;
            int sx = panel.AutoScrollPosition.X;
            int sy = panel.AutoScrollPosition.Y;
            int contentW = Math.Max(640, Math.Min(860, panel.ClientSize.Width - pad * 2));
            panel.SuspendLayout();
            try
            {
                HwPageTitleLbl.Location = new Point(pad + sx, 8 + sy);
                HwDirtyBar.Location = new Point(pad + sx + contentW - HwDirtyBar.Width, 14 + sy);
                int subY = Math.Max(42, 8 + HwPageTitleLbl.PreferredHeight + 1);
                HwPageSubLbl.SetBounds(pad + sx, subY + sy, Math.Max(220, contentW - HwDirtyBar.Width - 12), 18);
                int divY = subY + 21;
                HwPageDivider.SetBounds(pad + sx, divY + sy, contentW, 1);

                int hwY = divY + 11;
                HwCard.SetBounds(pad + sx, hwY + sy, contentW, 188);
                int innerW = contentW - 40;
                if (HwTestAlertBtn != null)
                {
                    HwTestAlertBtn.SetBounds(contentW - 20 - 190, 9, 190, 30);
                }
                HwAlertsEnabledToggle.SetBounds(20, 44, innerW, 26);

                int gap3 = 16;
                int col3W = Math.Max(140, (innerW - gap3 * 2) / 3);
                CpuTempLbl.Location = new Point(20, 78);
                CpuTempHost.SetBounds(20, 98, col3W, 28);
                GpuTempLbl.Location = new Point(20 + col3W + gap3, 78);
                GpuTempHost.SetBounds(20 + col3W + gap3, 98, col3W, 28);
                DiskLowLbl.Location = new Point(20 + (col3W + gap3) * 2, 78);
                DiskLowHost.SetBounds(20 + (col3W + gap3) * 2, 98, innerW - (col3W + gap3) * 2, 28);

                HwHelperLbl.SetBounds(20, 136, innerW, 18);
                HwAlertsFeedbackLbl.SetBounds(20, 158, innerW, 18);

                int battY = hwY + 188 + 12;
                if (BattTempCard != null)
                {
                    BattTempCard.SetBounds(pad + sx, battY + sy, contentW, 180);
                    BattTempAlertsEnabledToggle.SetBounds(20, 42, innerW, 26);

                    int gap2 = 18;
                    int col2W = Math.Max(180, (innerW - gap2) / 2);
                    BattTempWarnLbl.Location = new Point(20, 74);
                    BattTempWarnHost.SetBounds(20, 94, col2W, 28);
                    BattTempCritLbl.Location = new Point(20 + col2W + gap2, 74);
                    BattTempCritHost.SetBounds(20 + col2W + gap2, 94, innerW - col2W - gap2, 28);

                    BattTempHelperLbl.SetBounds(20, 130, innerW, 18);
                    BattTempFeedbackLbl.SetBounds(20, 150, innerW, 18);
                }
            }
            finally
            {
                panel.ResumeLayout(true);
            }
            SyncTabScrollReset(panel, 468);
        }

        private void SyncHwAlertsEnabledState()
        {
            bool enabled = (HwAlertsEnabledToggle != null && HwAlertsEnabledToggle.Checked);
            if (CpuTempInput != null) CpuTempInput.Enabled = enabled;
            if (GpuTempInput != null) GpuTempInput.Enabled = enabled;
            if (DiskLowInput != null) DiskLowInput.Enabled = enabled;
            if (CpuTempHost != null) CpuTempHost.Invalidate();
            if (GpuTempHost != null) GpuTempHost.Invalidate();
            if (DiskLowHost != null) DiskLowHost.Invalidate();

            bool battEnabled = (BattTempAlertsEnabledToggle != null && BattTempAlertsEnabledToggle.Checked);
            if (BattTempWarnInput != null) BattTempWarnInput.Enabled = battEnabled;
            if (BattTempCritInput != null) BattTempCritInput.Enabled = battEnabled;
            if (BattTempWarnHost != null) BattTempWarnHost.Invalidate();
            if (BattTempCritHost != null) BattTempCritHost.Invalidate();
        }

        private void LoadHwAlertsUi()
        {
            if (HwAlertsEnabledToggle == null) return;
            SuppressHwEvents = true;
            try
            {
                HwAlertsEnabledToggle.SetCheckedSilent(AppConfig.HwAlertsEnabled);
                CpuTempInput.Value = Math.Max(50, Math.Min(110, AppConfig.CpuTempAlertC));
                GpuTempInput.Value = Math.Max(50, Math.Min(110, AppConfig.GpuTempAlertC));
                DiskLowInput.Value = Math.Max(1, Math.Min(500, AppConfig.DiskLowAlertGB));

                if (BattTempAlertsEnabledToggle != null)
                {
                    int safeWarn = AppConfig.ClampPhoneBattWarnC(AppConfig.PhoneBattTempWarnC);
                    int safeCrit = AppConfig.ClampPhoneBattCritC(AppConfig.PhoneBattTempCritC, safeWarn);
                    BattTempAlertsEnabledToggle.SetCheckedSilent(AppConfig.PhoneBattTempAlertsEnabled);
                    BattTempWarnInput.Value = safeWarn;
                    BattTempCritInput.Value = safeCrit;
                    BattTempFeedbackLbl.Text = AppConfig.PhoneBattTempAlertsEnabled
                        ? ("Activas: leve " + safeWarn + " °C · peligrosa " + safeCrit + " °C (cierre manual)")
                        : "Alarmas de temperatura de batería desactivadas.";
                }

                SyncHwAlertsEnabledState();
                HwAlertsFeedbackLbl.Text = AppConfig.HwAlertsEnabled
                    ? ("Activas: CPU " + AppConfig.CpuTempAlertC + "°C · GPU " + AppConfig.GpuTempAlertC + "°C · Disco " + AppConfig.DiskLowAlertGB + " GB")
                    : "Alertas de hardware desactivadas.";
            }
            finally { SuppressHwEvents = false; }
            SetHwAlertsDirty(false);
        }

        private void DiscardHwAlertsChanges()
        {
            LoadHwAlertsUi();
        }

        private bool SaveHwAlertsToConfig()
        {
            AppConfig.HwAlertsEnabled = HwAlertsEnabledToggle.Checked;
            AppConfig.CpuTempAlertC = (int)CpuTempInput.Value;
            AppConfig.GpuTempAlertC = (int)GpuTempInput.Value;
            AppConfig.DiskLowAlertGB = (int)DiskLowInput.Value;
            if (BattTempAlertsEnabledToggle != null)
            {
                AppConfig.PhoneBattTempAlertsEnabled = BattTempAlertsEnabledToggle.Checked;
                int w = AppConfig.ClampPhoneBattWarnC((int)BattTempWarnInput.Value);
                int c = AppConfig.ClampPhoneBattCritC((int)BattTempCritInput.Value, w);
                AppConfig.PhoneBattTempWarnC = w;
                AppConfig.PhoneBattTempCritC = c;
            }
            AppConfig.Save(Program.BaseDir);
            Program.InvalidateStatsCache();
            LoadHwAlertsUi();
            return true;
        }
    }
}
