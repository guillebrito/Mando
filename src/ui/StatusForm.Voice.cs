using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Mando
{
    // ==================== TAB 5: COMANDOS DE VOZ ====================
    partial class StatusForm : Form
    {
        private class VoiceCommandRow
        {
            public Label ActionLbl;
            public Label ExamplesLbl;
            public string ActionText;
            public string ExamplesText;
        }

        private class VoiceCategoryBlock
        {
            public CardPanel Container;
            public Panel AccentBar;
            public Label TitleLbl;
            public CardPanel BadgeCard;
            public Label BadgeLbl;
            public Panel HeaderDiv;
            public List<VoiceCommandRow> Rows;
            public string ShortName;
            public string TitleText;
            public string BadgeText;
            public bool WorksOffline;
            public bool IsWarnBadge;
        }

        private bool VoiceDirty = false;
        private bool SuppressVoiceEvents = false;
        private int ActiveVoiceCategoryIndex = 0;

        private Panel VoiceRootTab;
        private Panel VoiceColumn;
        private Label VoicePageTitleLbl;
        private Label VoicePageSubLbl;
        private CardPanel VoiceDirtyBar;
        private Label VoiceDirtyLbl;
        private FlatButton VoiceDiscardBtn;
        private FlatButton VoiceSaveBtn;
        private Panel VoicePageDivider;

        // Section 1: Activación de voz (2-column compact grid, expanded by default)
        private CollapsibleSection VoiceTriggersSection;
        private FlatToggle VoiceProxToggle;
        private Label VoiceProxDescLbl;
        private FlatToggle VoiceHotkeyToggle;
        private Label VoiceHotkeyDescLbl;
        private Panel VoiceTriggersDiv1;
        private FlatToggle VoiceBtButtonToggle;
        private Label VoiceBtButtonDescLbl;
        private FlatToggle VoiceGamepadToggle;
        private Label VoiceGamepadDescLbl;
        private Panel VoiceTriggersDiv2;
        private FlatToggle VoiceWhisperRamToggle;
        private Label VoiceWhisperRamDescLbl;

        // Section 2: Guía de comandos de voz (collapsed by default, category pills + search)
        private CollapsibleSection VoiceGuideSection;
        private FlatInputHost VoiceGuideSearchHost;
        private Panel VoiceGuideSearchInner;
        private TextBox VoiceGuideSearchBox;
        private Label VoiceGuideSearchCueLbl;
        private FlatButton VoiceGuideClearBtn;
        private List<FlatButton> VoiceCatTabButtons = new List<FlatButton>();
        private Panel VoiceGuideViewport;
        private Label VoiceGuideEmptyLbl;
        private List<VoiceCategoryBlock> VoiceCategories = new List<VoiceCategoryBlock>();
        private Label VoiceTipLbl;

        private void BuildVoiceTab(Panel panel)
        {
            VoiceRootTab = panel;
            VoiceRootTab.AutoScroll = true;
            VoiceRootTab.BackColor = Palette.Bg;
            VoiceRootTab.Padding = new Padding(0);
            VoiceCategories.Clear();
            VoiceCatTabButtons.Clear();

            VoiceColumn = new Panel();
            VoiceColumn.Location = new Point(0, 0);
            VoiceColumn.Size = new Size(820, 560);
            VoiceColumn.BackColor = Palette.Bg;
            VoiceRootTab.Controls.Add(VoiceColumn);

            // --- Page Header ---
            VoicePageTitleLbl = new Label();
            VoicePageTitleLbl.Text = "Comandos de Voz";
            VoicePageTitleLbl.Font = DisplayFont;
            VoicePageTitleLbl.ForeColor = Palette.Text;
            VoicePageTitleLbl.BackColor = Palette.Bg;
            VoicePageTitleLbl.Location = new Point(20, 14);
            VoicePageTitleLbl.AutoSize = true;
            VoiceColumn.Controls.Add(VoicePageTitleLbl);

            VoicePageSubLbl = new Label();
            VoicePageSubLbl.Text = "Activación rápida (es-AR) · IR, Clima y Fútbol funcionan incluso con la PC apagada.";
            VoicePageSubLbl.Font = MetaFont;
            VoicePageSubLbl.ForeColor = Palette.Muted;
            VoicePageSubLbl.BackColor = Palette.Bg;
            VoicePageSubLbl.AutoSize = false;
            VoiceColumn.Controls.Add(VoicePageSubLbl);

            BuildDirtyBar(
                VoiceColumn,
                out VoiceDirtyBar,
                out VoiceDirtyLbl,
                out VoiceDiscardBtn,
                out VoiceSaveBtn,
                delegate { DiscardVoiceChanges(); },
                delegate { SaveVoiceToConfig(); }
            );

            VoicePageDivider = new Panel();
            VoicePageDivider.Height = 1;
            VoicePageDivider.BackColor = Palette.Border;
            VoiceColumn.Controls.Add(VoicePageDivider);

            // --- Section 1: Activación de voz (2-column grid, 204px body) ---
            VoiceTriggersSection = MakeCollapsibleSection(VoiceColumn, "Activación de voz", "", 204, true);
            VoiceTriggersSection.ExpandedChanged += delegate
            {
                if (VoiceTriggersSection.Expanded && VoiceRootTab.ClientSize.Height < 664 && VoiceGuideSection != null && VoiceGuideSection.Expanded)
                {
                    VoiceGuideSection.SetExpandedSilent(false);
                }
                LayoutVoiceView();
            };

            Panel tBody = VoiceTriggersSection.BodyPanel;

            VoiceProxToggle = MakeVoiceToggle(tBody, "Sensor de proximidad");
            VoiceProxDescLbl = MakeVoiceDesc(tBody, "Mano cerca del celular (< 0.9 s). Procesa en PC con respaldo offline.");

            VoiceHotkeyToggle = MakeVoiceToggle(tBody, "Ctrl + RePág (PC)");
            VoiceHotkeyDescLbl = MakeVoiceDesc(tBody, "Micrófono predeterminado de Windows solo durante el comando (0% reposo).");

            VoiceTriggersDiv1 = new Panel();
            VoiceTriggersDiv1.Height = 1;
            VoiceTriggersDiv1.BackColor = Palette.Border;
            tBody.Controls.Add(VoiceTriggersDiv1);

            VoiceBtButtonToggle = MakeVoiceToggle(tBody, "Auriculares Bluetooth");
            VoiceBtButtonDescLbl = MakeVoiceDesc(tBody, "Triple toque 'Anterior' en BT; abre su mic solo al hablar (mantiene audio HD).");

            VoiceGamepadToggle = MakeVoiceToggle(tBody, "Joystick PlayStation");
            VoiceGamepadDescLbl = MakeVoiceDesc(tBody, "Mantené Share + clic de touchpad (micrófono predeterminado de Windows).");

            VoiceTriggersDiv2 = new Panel();
            VoiceTriggersDiv2.Height = 1;
            VoiceTriggersDiv2.BackColor = Palette.Border;
            tBody.Controls.Add(VoiceTriggersDiv2);

            VoiceWhisperRamToggle = MakeVoiceToggle(tBody, "Mantener Whisper cargado en memoria (respuesta instantánea)");
            VoiceWhisperRamDescLbl = MakeVoiceDesc(tBody, "Listo en VRAM/RAM (0% en reposo) y se descarga al abrir juegos pesados. Desactivado: carga y libera por consulta.");

            // --- Section 2: Guía de comandos de voz (collapsed by default, category pills + search) ---
            VoiceGuideSection = MakeCollapsibleSection(
                VoiceColumn,
                "Guía de comandos de voz",
                "7 categorías · Aire, TV, Apps, Web, Audio, Fútbol, PC/Cel",
                252,
                false
            );
            VoiceGuideSection.ExpandedChanged += delegate
            {
                if (VoiceGuideSection.Expanded && VoiceRootTab.ClientSize.Height < 664 && VoiceTriggersSection != null && VoiceTriggersSection.Expanded)
                {
                    VoiceTriggersSection.SetExpandedSilent(false);
                }
                LayoutVoiceView();
            };

            Panel gBody = VoiceGuideSection.BodyPanel;

            // Search input with cue placeholder
            VoiceGuideSearchHost = new FlatInputHost();
            VoiceGuideSearchHost.Padding = new Padding(8, 5, 8, 5);
            VoiceGuideSearchHost.ApplyPalette(Palette);
            gBody.Controls.Add(VoiceGuideSearchHost);

            VoiceGuideSearchInner = new Panel();
            VoiceGuideSearchInner.Dock = DockStyle.Fill;
            VoiceGuideSearchInner.BackColor = Palette.Input;

            VoiceGuideSearchBox = new TextBox();
            VoiceGuideSearchBox.Dock = DockStyle.Fill;
            VoiceGuideSearchBox.BorderStyle = BorderStyle.None;
            VoiceGuideSearchBox.BackColor = Palette.Input;
            VoiceGuideSearchBox.ForeColor = Palette.Text;
            VoiceGuideSearchBox.Font = BodyFont;
            VoiceGuideSearchBox.TextChanged += delegate
            {
                UpdateVoiceSearchCue();
                if (VoiceGuideClearBtn != null)
                {
                    VoiceGuideClearBtn.Visible = !string.IsNullOrEmpty(VoiceGuideSearchBox.Text);
                }
                LayoutVoiceView();
            };
            VoiceGuideSearchBox.Enter += delegate { UpdateVoiceSearchCue(); };
            VoiceGuideSearchBox.Leave += delegate { UpdateVoiceSearchCue(); };

            VoiceGuideSearchCueLbl = new Label();
            VoiceGuideSearchCueLbl.Text = "Buscar comando (ej. aire, youtube, discord, bluetooth)...";
            VoiceGuideSearchCueLbl.Font = MetaFont;
            VoiceGuideSearchCueLbl.ForeColor = Palette.Muted;
            VoiceGuideSearchCueLbl.BackColor = Palette.Input;
            VoiceGuideSearchCueLbl.Dock = DockStyle.Fill;
            VoiceGuideSearchCueLbl.TextAlign = ContentAlignment.MiddleLeft;
            VoiceGuideSearchCueLbl.Cursor = Cursors.IBeam;
            VoiceGuideSearchCueLbl.Click += delegate { VoiceGuideSearchBox.Focus(); };

            VoiceGuideSearchInner.Controls.Add(VoiceGuideSearchBox);
            VoiceGuideSearchInner.Controls.Add(VoiceGuideSearchCueLbl);
            VoiceGuideSearchCueLbl.BringToFront();
            VoiceGuideSearchHost.Controls.Add(VoiceGuideSearchInner);
            VoiceGuideSearchHost.BindInput(VoiceGuideSearchBox);

            VoiceGuideClearBtn = MakeFlatButton(gBody, "Limpiar", 328, 10, 72, 28, "ghost");
            VoiceGuideClearBtn.Font = MetaBoldFont;
            VoiceGuideClearBtn.Visible = false;
            VoiceGuideClearBtn.Click += delegate
            {
                VoiceGuideSearchBox.Text = "";
                VoiceGuideSearchBox.Focus();
            };

            // Viewport holding active category card (or filtered search results with inner scroll if needed)
            VoiceGuideViewport = new Panel();
            VoiceGuideViewport.BackColor = Palette.Card;
            VoiceGuideViewport.AutoScroll = true;
            gBody.Controls.Add(VoiceGuideViewport);

            VoiceGuideEmptyLbl = new Label();
            VoiceGuideEmptyLbl.Text = "No se encontraron comandos que coincidan con tu búsqueda.";
            VoiceGuideEmptyLbl.Font = MetaFont;
            VoiceGuideEmptyLbl.ForeColor = Palette.Muted;
            VoiceGuideEmptyLbl.BackColor = Palette.Card;
            VoiceGuideEmptyLbl.TextAlign = ContentAlignment.MiddleCenter;
            VoiceGuideEmptyLbl.Visible = false;
            VoiceGuideViewport.Controls.Add(VoiceGuideEmptyLbl);

            AddVoiceCategory(
                "Aire",
                "1. Aire Acondicionado",
                "IR · Funciona sin PC",
                true,
                false,
                new string[] {
                    "Encender / Apagar",
                    "Temperatura",
                    "Modos y ventilador",
                    "Extras",
                    "Temporizador"
                },
                new string[] {
                    "\"Prendé el aire\"  ·  \"Apagá el aire\"",
                    "\"Poné el aire en 24\"  ·  \"Prendé el aire en 23 frío\"  ·  \"Subí / bajá el aire\"",
                    "\"Aire en frío / calor / seco / ventilador / auto\"  ·  \"Ventilador bajo / medio / alto\"",
                    "\"Aire turbo\"  ·  \"Aire swing\"  ·  \"Aire luz\"  ·  \"Aire modo sueño\"  ·  \"Aire en 24 turbo\"",
                    "\"Apagá el aire en 30 minutos\"  ·  \"En 2 horas\"  ·  \"Cancelá el temporizador del aire\""
                }
            );

            AddVoiceCategory(
                "TV",
                "2. Televisión Philips",
                "IR · Funciona sin PC",
                true,
                false,
                new string[] {
                    "Encender / Apagar",
                    "Volumen",
                    "Canales y fuente",
                    "Navegación"
                },
                new string[] {
                    "\"Prendé la tele\"  ·  \"Apagá la tele\"",
                    "\"Subí / bajá el volumen de la tele\"  ·  \"Silenciá la tele\"",
                    "\"Canal siguiente / anterior\"  ·  \"Cambiá a HDMI / fuente\"",
                    "\"Menú / inicio tele\"  ·  \"Info tele\"  ·  \"Atrás tele\"  ·  \"Opciones tele\""
                }
            );

            AddVoiceCategory(
                "Apps",
                "3. Apps, Juegos y Botonera",
                "Requiere PC",
                false,
                false,
                new string[] {
                    "Abrir (enfoca si abierta)",
                    "Cerrar app",
                    "Juegos",
                    "Utilidades"
                },
                new string[] {
                    "\"Abrí Stremio\"  ·  \"Abrí Discord\"  ·  \"Abrí YouTube Music\"  ·  \"Abrí WhatsApp\"  ·  \"Abrí [botón]\"",
                    "\"Cerrá Stremio\"  ·  \"Cerrá Discord\"  ·  \"Cerrá YouTube Music\"  ·  \"Cerrá [app o botón]\"",
                    "\"Abrí juegos\"  ·  \"Abrí [nombre del juego]\"",
                    "\"Captura de pantalla\"  ·  \"Recorte\"  ·  \"Portapapeles\"  ·  \"Escritorio\"  ·  \"Prendé / apagá el Bluetooth\""
                }
            );

            AddVoiceCategory(
                "Web",
                "4. Búsquedas Web (Chrome · Monitor 2)",
                "Requiere PC",
                false,
                false,
                new string[] {
                    "Google",
                    "YouTube",
                    "Gemini (extensión)"
                },
                new string[] {
                    "\"Buscá en Google [consulta]\"  ·  \"Googleá [consulta]\"  ·  \"Buscá [consulta]\"",
                    "\"Buscá en YouTube [consulta]\"  ·  \"Poné en YouTube [consulta]\"",
                    "\"Buscá en Gemini [consulta]\"  ·  \"Preguntale a Gemini [consulta]\""
                }
            );

            AddVoiceCategory(
                "Audio",
                "5. Audio, Música y Discord",
                "Requiere PC",
                false,
                false,
                new string[] {
                    "Volumen PC",
                    "Música",
                    "Micrófono y Discord"
                },
                new string[] {
                    "\"Subí / bajá el volumen\"  ·  \"Volumen al 40\"  ·  \"Silenciá la PC\"  ·  \"Cambiá la salida de audio\"",
                    "\"Pausá / reproducí la música\"  ·  \"Siguiente canción\"  ·  \"Canción anterior\"",
                    "\"Muteá / desmuteá el micrófono\"  ·  \"Ensordecer Discord\"  ·  \"Salí de voz\"  ·  \"Abrí Discord hub\""
                }
            );

            AddVoiceCategory(
                "Fútbol",
                "6. Fútbol, Clima y Pantallas",
                "Funciona sin PC",
                true,
                false,
                new string[] {
                    "Fútbol",
                    "Clima",
                    "Pantallas"
                },
                new string[] {
                    "\"Ver partido de Boca\"  ·  \"Cómo va River\"  ·  \"Modo estadio [equipo]\"",
                    "\"Mostrá el clima\"  ·  \"Pronóstico\"",
                    "\"Andá a rendimiento\"  ·  \"Andá a botonera\"  ·  \"Andá a clima / fútbol\"  ·  \"Andá a modo cine\""
                }
            );

            AddVoiceCategory(
                "PC / Cel",
                "7. Celular y Energía PC",
                "Confirmación 5 s",
                false,
                true,
                new string[] {
                    "Celular (sin PC)",
                    "Bloquear PC",
                    "Energía (5 s cancelar)"
                },
                new string[] {
                    "\"Prendé / apagá la linterna\"  ·  \"Apagá la pantalla del celular\"  ·  \"Modo noche\"  ·  \"Subí / bajá el brillo\"",
                    "\"Bloqueá la PC\"",
                    "\"Suspendé la PC\"  ·  \"Reiniciá la PC\"  ·  \"Apagá la PC\"  ·  \"Activá / desactivá USB Internet (5 s)\""
                }
            );

            // Build category pill buttons
            for (int i = 0; i < VoiceCategories.Count; i++)
            {
                int idx = i;
                FlatButton tabBtn = new FlatButton();
                tabBtn.Text = VoiceCategories[i].ShortName;
                tabBtn.Font = (i == ActiveVoiceCategoryIndex) ? MetaBoldFont : MetaFont;
                tabBtn.Variant = (i == ActiveVoiceCategoryIndex) ? "segmented-active" : "segmented";
                tabBtn.ApplyPalette(Palette);
                tabBtn.Click += delegate
                {
                    ActiveVoiceCategoryIndex = idx;
                    if (VoiceGuideSearchBox != null && !string.IsNullOrEmpty(VoiceGuideSearchBox.Text))
                    {
                        VoiceGuideSearchBox.Text = "";
                    }
                    UpdateVoiceCategoryTabs();
                    LayoutVoiceView();
                };
                gBody.Controls.Add(tabBtn);
                VoiceCatTabButtons.Add(tabBtn);
            }

            VoiceTipLbl = new Label();
            VoiceTipLbl.Text = "Tip: los botones de Botonera se reconocen con \"Abrí <nombre>\" o \"Cerrá <nombre>\". \"Abrí\" nunca cierra una app abierta.";
            VoiceTipLbl.Font = MetaFont;
            VoiceTipLbl.ForeColor = Palette.Muted;
            VoiceTipLbl.BackColor = Palette.Card;
            VoiceTipLbl.AutoSize = false;
            gBody.Controls.Add(VoiceTipLbl);

            VoiceRootTab.Resize += delegate { LayoutVoiceView(); };
            UpdateVoiceCategoryTabs();
            UpdateVoiceSearchCue();
            LayoutVoiceView();
        }

        private FlatToggle MakeVoiceToggle(Control parent, string label)
        {
            FlatToggle t = new FlatToggle();
            t.LabelText = label;
            t.Font = BodyBoldFont;
            t.ApplyPalette(Palette);
            t.CheckedChanged += delegate
            {
                if (SuppressVoiceEvents) return;
                SetVoiceDirty(true);
            };
            parent.Controls.Add(t);
            return t;
        }

        private Label MakeVoiceDesc(Control parent, string text)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = MetaFont;
            lbl.ForeColor = Palette.Muted;
            lbl.BackColor = Palette.Card;
            lbl.AutoSize = false;
            parent.Controls.Add(lbl);
            return lbl;
        }

        private void UpdateVoiceSearchCue()
        {
            if (VoiceGuideSearchCueLbl == null || VoiceGuideSearchBox == null) return;
            bool showCue = string.IsNullOrEmpty(VoiceGuideSearchBox.Text);
            VoiceGuideSearchCueLbl.Visible = showCue;
            if (showCue) VoiceGuideSearchCueLbl.BringToFront();
            else VoiceGuideSearchBox.BringToFront();
        }

        private void UpdateVoiceCategoryTabs()
        {
            bool searching = (VoiceGuideSearchBox != null && !string.IsNullOrEmpty(VoiceGuideSearchBox.Text.Trim()));
            for (int i = 0; i < VoiceCatTabButtons.Count; i++)
            {
                FlatButton b = VoiceCatTabButtons[i];
                bool active = (!searching && i == ActiveVoiceCategoryIndex);
                b.Variant = active ? "segmented-active" : "segmented";
                b.Font = active ? MetaBoldFont : MetaFont;
                b.ApplyPalette(Palette);
                b.Invalidate();
            }
        }

        private void AddVoiceCategory(
            string shortName,
            string title,
            string badgeText,
            bool worksOffline,
            bool isWarnBadge,
            string[] actions,
            string[] examples)
        {
            VoiceCategoryBlock block = new VoiceCategoryBlock();
            block.ShortName = shortName;
            block.TitleText = title;
            block.BadgeText = badgeText;
            block.WorksOffline = worksOffline;
            block.IsWarnBadge = isWarnBadge;
            block.Rows = new List<VoiceCommandRow>();

            Color badgeBg = worksOffline ? Palette.OkBg : (isWarnBadge ? Palette.WarnBg : Palette.Card);
            Color badgeBorder = worksOffline ? Palette.Ok : (isWarnBadge ? Palette.Warn : Palette.BorderStrong);
            Color badgeFg = worksOffline ? Palette.Ok : (isWarnBadge ? Palette.Warn : Palette.TextSecondary);
            Color accentBarColor = worksOffline ? Palette.Ok : (isWarnBadge ? Palette.Warn : Palette.Accent);

            CardPanel box = new CardPanel();
            box.CornerRadius = Palette.ControlRadius;
            box.BorderThickness = 1;
            box.BackColor = Palette.Elevated;
            box.FillColor = Palette.Elevated;
            box.BorderColor = Palette.Border;
            VoiceGuideViewport.Controls.Add(box);
            block.Container = box;

            Panel accentBar = new Panel();
            accentBar.BackColor = accentBarColor;
            box.Controls.Add(accentBar);
            block.AccentBar = accentBar;

            Label titleLbl = new Label();
            titleLbl.Text = title;
            titleLbl.Font = BodyBoldFont;
            titleLbl.ForeColor = Palette.Text;
            titleLbl.BackColor = Palette.Elevated;
            titleLbl.AutoSize = true;
            box.Controls.Add(titleLbl);
            block.TitleLbl = titleLbl;

            CardPanel badgeCard = new CardPanel();
            badgeCard.CornerRadius = Palette.ControlRadius;
            badgeCard.BorderThickness = 1;
            badgeCard.BackColor = badgeBg;
            badgeCard.FillColor = badgeBg;
            badgeCard.BorderColor = badgeBorder;
            box.Controls.Add(badgeCard);
            block.BadgeCard = badgeCard;

            Label badgeLbl = new Label();
            badgeLbl.Text = badgeText;
            badgeLbl.Font = MetaBoldFont;
            badgeLbl.ForeColor = badgeFg;
            badgeLbl.BackColor = badgeBg;
            badgeLbl.TextAlign = ContentAlignment.MiddleCenter;
            badgeLbl.AutoSize = false;
            badgeCard.Controls.Add(badgeLbl);
            block.BadgeLbl = badgeLbl;

            Panel headerDiv = new Panel();
            headerDiv.Height = 1;
            headerDiv.BackColor = Palette.Border;
            box.Controls.Add(headerDiv);
            block.HeaderDiv = headerDiv;

            int count = Math.Min(actions.Length, examples.Length);
            for (int i = 0; i < count; i++)
            {
                VoiceCommandRow row = new VoiceCommandRow();
                row.ActionText = actions[i];
                row.ExamplesText = examples[i];

                Label actLbl = new Label();
                actLbl.Text = row.ActionText;
                actLbl.Font = MetaBoldFont;
                actLbl.ForeColor = Palette.Text;
                actLbl.BackColor = Palette.Elevated;
                actLbl.AutoSize = false;
                box.Controls.Add(actLbl);
                row.ActionLbl = actLbl;

                Label exLbl = new Label();
                exLbl.Text = row.ExamplesText;
                exLbl.Font = MetaFont;
                exLbl.ForeColor = Palette.TextSecondary;
                exLbl.BackColor = Palette.Elevated;
                exLbl.AutoSize = false;
                box.Controls.Add(exLbl);
                row.ExamplesLbl = exLbl;

                block.Rows.Add(row);
            }

            VoiceCategories.Add(block);
        }

        private void SetVoiceDirty(bool dirty)
        {
            VoiceDirty = dirty;
            if (VoiceDirtyBar != null)
            {
                VoiceDirtyBar.Visible = dirty;
            }
            if (VoiceTriggersSection != null && dirty)
            {
                VoiceTriggersSection.SummaryText = "Cambios sin guardar";
            }
            SyncNavDirtyDots();
            LayoutVoiceView();
        }

        private static string NormalizeVoiceSearch(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string formD = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            System.Text.StringBuilder sb = new System.Text.StringBuilder(formD.Length);
            for (int i = 0; i < formD.Length; i++)
            {
                System.Globalization.UnicodeCategory uc = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(formD[i]);
                if (uc != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(formD[i]);
                }
            }
            return sb.ToString().Trim();
        }

        private void LoadVoiceUi()
        {
            if (VoiceProxToggle == null || VoiceHotkeyToggle == null || VoiceBtButtonToggle == null) return;
            SuppressVoiceEvents = true;
            try
            {
                VoiceProxToggle.SetCheckedSilent(AppConfig.VoiceProximityEnabled);
                VoiceHotkeyToggle.SetCheckedSilent(AppConfig.VoiceHotkeyEnabled);
                VoiceBtButtonToggle.SetCheckedSilent(AppConfig.VoiceBtButtonEnabled);
                if (VoiceGamepadToggle != null) VoiceGamepadToggle.SetCheckedSilent(AppConfig.VoiceGamepadEnabled);
                if (VoiceWhisperRamToggle != null) VoiceWhisperRamToggle.SetCheckedSilent(AppConfig.VoiceWhisperKeepLoaded);
                UpdateVoiceFeedbackSummary();
            }
            finally
            {
                SuppressVoiceEvents = false;
            }
            SetVoiceDirty(false);
        }

        private void UpdateVoiceFeedbackSummary()
        {
            if (VoiceTriggersSection == null) return;
            List<string> active = new List<string>();
            if (AppConfig.VoiceProximityEnabled) active.Add("Proximidad");
            if (AppConfig.VoiceHotkeyEnabled) active.Add("Ctrl+RePág");
            if (AppConfig.VoiceBtButtonEnabled) active.Add("BT");
            if (AppConfig.VoiceGamepadEnabled) active.Add("Joystick");
            if (active.Count == 0) VoiceTriggersSection.SummaryText = "Activación desactivada";
            else VoiceTriggersSection.SummaryText = "Activos: " + string.Join(", ", active.ToArray());
        }

        private void DiscardVoiceChanges()
        {
            LoadVoiceUi();
            if (VoiceTriggersSection != null)
            {
                VoiceTriggersSection.SummaryText = "Cambios descartados";
            }
        }

        private bool SaveVoiceToConfig()
        {
            if (VoiceProxToggle == null || VoiceHotkeyToggle == null || VoiceBtButtonToggle == null) return true;
            AppConfig.VoiceProximityEnabled = VoiceProxToggle.Checked;
            AppConfig.VoiceHotkeyEnabled = VoiceHotkeyToggle.Checked;
            AppConfig.VoiceBtButtonEnabled = VoiceBtButtonToggle.Checked;
            if (VoiceGamepadToggle != null) AppConfig.VoiceGamepadEnabled = VoiceGamepadToggle.Checked;
            if (VoiceWhisperRamToggle != null) AppConfig.VoiceWhisperKeepLoaded = VoiceWhisperRamToggle.Checked;
            AppConfig.Save(Program.BaseDir);
            if (MonitorAppContext.ActiveInstance != null)
            {
                MonitorAppContext.ActiveInstance.SyncVoiceHotkey();
            }
            PcVoiceOnDemand.NotifyConfigChanged();
            AppConfig.InvalidateClientConfigCache();
            Program.InvalidateStatsCache();
            LoadVoiceUi();
            if (VoiceTriggersSection != null)
            {
                if (AppConfig.VoiceHotkeyEnabled && !Program.VoiceHotkeyOk)
                {
                    VoiceTriggersSection.SummaryText = "Guardado · Ctrl+RePág ocupado en Windows";
                }
                else
                {
                    VoiceTriggersSection.SummaryText = "Guardado · sincronizado con celular";
                }
            }
            return true;
        }

        private int LayoutVoiceCategoriesInViewport(int vpInnerW, bool hasSearch, string searchNorm, out int visibleCats)
        {
            int actionColW = 148;
            int rowLeft = 14;
            int cGap = 10;
            int rightPad = 12;
            int examplesColW = Math.Max(160, vpInnerW - rowLeft - actionColW - cGap - rightPad);

            int cy = 0;
            visibleCats = 0;
            for (int i = 0; i < VoiceCategories.Count; i++)
            {
                VoiceCategoryBlock block = VoiceCategories[i];
                bool showBlock;
                if (!hasSearch)
                {
                    showBlock = (i == ActiveVoiceCategoryIndex);
                    for (int r = 0; r < block.Rows.Count; r++)
                    {
                        block.Rows[r].ActionLbl.Visible = showBlock;
                        block.Rows[r].ExamplesLbl.Visible = showBlock;
                    }
                }
                else
                {
                    bool catMatch =
                        NormalizeVoiceSearch(block.TitleText).Contains(searchNorm) ||
                        NormalizeVoiceSearch(block.BadgeText).Contains(searchNorm);
                    int matchingRows = 0;
                    for (int r = 0; r < block.Rows.Count; r++)
                    {
                        VoiceCommandRow row = block.Rows[r];
                        bool rowShow = catMatch ||
                            NormalizeVoiceSearch(row.ActionText).Contains(searchNorm) ||
                            NormalizeVoiceSearch(row.ExamplesText).Contains(searchNorm);
                        row.ActionLbl.Visible = rowShow;
                        row.ExamplesLbl.Visible = rowShow;
                        if (rowShow) matchingRows++;
                    }
                    showBlock = (matchingRows > 0);
                }

                block.Container.Visible = showBlock;
                if (!showBlock) continue;
                visibleCats++;

                Size badgeTextSize = TextRenderer.MeasureText(block.BadgeText, MetaBoldFont);
                int badgeW = Math.Max(88, Math.Min(164, badgeTextSize.Width + 18));
                int badgeH = 20;

                block.TitleLbl.Location = new Point(rowLeft, 8);
                block.BadgeCard.SetBounds(vpInnerW - rightPad - badgeW, 7, badgeW, badgeH);
                block.BadgeLbl.SetBounds(4, 1, badgeW - 8, badgeH - 2);
                block.HeaderDiv.SetBounds(rowLeft, 31, vpInnerW - rowLeft - rightPad, 1);

                int ry = 37;
                for (int r = 0; r < block.Rows.Count; r++)
                {
                    VoiceCommandRow row = block.Rows[r];
                    if (!row.ActionLbl.Visible) continue;
                    int actH = MeasureWrappedHeight(row.ActionText, MetaBoldFont, actionColW);
                    int exH = MeasureWrappedHeight(row.ExamplesText, MetaFont, examplesColW);
                    int rowH = Math.Max(18, Math.Max(actH, exH));

                    row.ActionLbl.SetBounds(rowLeft, ry, actionColW, rowH);
                    row.ExamplesLbl.SetBounds(rowLeft + actionColW + cGap, ry, examplesColW, rowH);
                    ry += rowH + 4;
                }

                int boxH = ry + 5;
                block.AccentBar.SetBounds(1, 1, 3, boxH - 2);
                block.Container.SetBounds(0, cy, vpInnerW, boxH);
                cy += boxH + 8;
            }
            return cy;
        }

        private void LayoutVoiceView()
        {
            if (VoiceRootTab == null || VoiceColumn == null || VoiceTriggersSection == null || VoiceGuideSection == null) return;

            if (VoiceRootTab.ClientSize.Height > 0 && VoiceRootTab.ClientSize.Height < 668 && VoiceTriggersSection.Expanded && VoiceGuideSection.Expanded)
            {
                VoiceGuideSection.SetExpandedSilent(false);
            }

            int pad = 20;
            int availW = VoiceRootTab.ClientSize.Width;
            int contentW = Math.Max(640, Math.Min(860, availW - pad * 2));
            int colW = Math.Max(availW, pad * 2 + contentW);
            int secInnerW = contentW - 30;

            VoiceColumn.SuspendLayout();
            try
            {
                // Header
                VoicePageTitleLbl.Location = new Point(pad, 8);
                bool dirtyVisible = (VoiceDirtyBar != null && VoiceDirtyBar.Visible);
                if (VoiceDirtyBar != null)
                {
                    VoiceDirtyBar.Location = new Point(pad + contentW - VoiceDirtyBar.Width, 14);
                }
                int subY = Math.Max(42, 8 + VoicePageTitleLbl.PreferredHeight + 1);
                int subW = dirtyVisible ? Math.Max(200, contentW - VoiceDirtyBar.Width - 12) : contentW;
                VoicePageSubLbl.SetBounds(pad, subY, subW, 18);
                int divY = subY + 21;
                VoicePageDivider.SetBounds(pad, divY, contentW, 1);

                // Section 1: Activación de voz (2-column balanced grid)
                int triggersY = divY + 10;
                int colGap = 18;
                int halfW = Math.Max(220, (secInnerW - colGap) / 2);
                int leftX = 14;
                int rightX = leftX + halfW + colGap;

                VoiceProxToggle.SetBounds(leftX, 10, halfW, 24);
                VoiceProxDescLbl.SetBounds(leftX + 46, 35, Math.Max(140, halfW - 46), 30);

                VoiceHotkeyToggle.SetBounds(rightX, 10, halfW, 24);
                VoiceHotkeyDescLbl.SetBounds(rightX + 46, 35, Math.Max(140, halfW - 46), 30);

                VoiceTriggersDiv1.SetBounds(leftX, 70, secInnerW, 1);

                VoiceBtButtonToggle.SetBounds(leftX, 78, halfW, 24);
                VoiceBtButtonDescLbl.SetBounds(leftX + 46, 103, Math.Max(140, halfW - 46), 30);

                VoiceGamepadToggle.SetBounds(rightX, 78, halfW, 24);
                VoiceGamepadDescLbl.SetBounds(rightX + 46, 103, Math.Max(140, halfW - 46), 30);

                VoiceTriggersDiv2.SetBounds(leftX, 138, secInnerW, 1);

                VoiceWhisperRamToggle.SetBounds(leftX, 146, secInnerW, 24);
                VoiceWhisperRamDescLbl.SetBounds(leftX + 46, 171, Math.Max(200, secInnerW - 46), 28);

                VoiceTriggersSection.BodyHeight = 204;
                int triggersH = VoiceTriggersSection.GetPreferredHeight();
                VoiceTriggersSection.SetBounds(pad, triggersY, contentW, triggersH);

                // Section 2: Guía de comandos (search + 7 category pills + active category card)
                int guideY = triggersY + triggersH + 10;
                string searchNorm = (VoiceGuideSearchBox != null) ? NormalizeVoiceSearch(VoiceGuideSearchBox.Text) : "";
                bool hasSearch = !string.IsNullOrEmpty(searchNorm);
                UpdateVoiceCategoryTabs();

                int clearReserve = hasSearch ? 78 : 0;
                int searchW = Math.Max(180, secInnerW - clearReserve);
                VoiceGuideSearchHost.SetBounds(leftX, 10, searchW, 28);
                if (VoiceGuideClearBtn != null)
                {
                    VoiceGuideClearBtn.Visible = hasSearch;
                    VoiceGuideClearBtn.SetBounds(leftX + searchW + 6, 10, 72, 28);
                }

                // 7 category pills in 1 row
                int catCount = VoiceCatTabButtons.Count;
                int tabGap = 5;
                int tabW = catCount > 0 ? Math.Max(60, (secInnerW - tabGap * (catCount - 1)) / catCount) : 80;
                for (int i = 0; i < catCount; i++)
                {
                    int w = (i == catCount - 1) ? (secInnerW - (tabW + tabGap) * (catCount - 1)) : tabW;
                    VoiceCatTabButtons[i].SetBounds(leftX + i * (tabW + tabGap), 44, w, 26);
                }

                // Viewport height adapts when triggers are collapsed
                int viewportH = VoiceTriggersSection.Expanded ? 168 : 260;
                VoiceGuideViewport.SetBounds(leftX, 76, secInnerW, viewportH);

                int scrollReserve = SystemInformation.VerticalScrollBarWidth + 4;
                int vpInnerW = hasSearch ? Math.Max(240, secInnerW - scrollReserve) : Math.Max(240, secInnerW - 2);
                int visibleCats;

                int cy = 0;
                VoiceGuideViewport.SuspendLayout();
                try
                {
                    cy = LayoutVoiceCategoriesInViewport(vpInnerW, hasSearch, searchNorm, out visibleCats);
                    if (!hasSearch && cy > viewportH)
                    {
                        vpInnerW = Math.Max(240, secInnerW - scrollReserve);
                        cy = LayoutVoiceCategoriesInViewport(vpInnerW, hasSearch, searchNorm, out visibleCats);
                    }

                    if (VoiceGuideEmptyLbl != null)
                    {
                        VoiceGuideEmptyLbl.Visible = (visibleCats == 0);
                        if (visibleCats == 0)
                        {
                            VoiceGuideEmptyLbl.SetBounds(0, 20, vpInnerW, 32);
                        }
                    }
                    if (!hasSearch && cy <= viewportH)
                    {
                        if (VoiceGuideViewport.AutoScrollPosition.Y != 0) VoiceGuideViewport.AutoScrollPosition = new Point(0, 0);
                    }
                }
                finally
                {
                    VoiceGuideViewport.ResumeLayout(true);
                }
                SyncTabScrollReset(VoiceGuideViewport, cy);

                int tipY = 76 + viewportH + 6;
                VoiceTipLbl.SetBounds(leftX, tipY, secInnerW, 18);

                VoiceGuideSection.BodyHeight = tipY + 24;
                int guideH = VoiceGuideSection.GetPreferredHeight();
                VoiceGuideSection.SetBounds(pad, guideY, contentW, guideH);

                int totalH = guideY + guideH + 12;
                if (VoiceColumn.Width != colW || VoiceColumn.Height != totalH)
                {
                    VoiceColumn.Size = new Size(colW, totalH);
                }
            }
            finally
            {
                VoiceColumn.ResumeLayout(true);
            }
            SyncTabScrollReset(VoiceRootTab, VoiceColumn.Height);
        }

        private void ApplyVoiceTheme()
        {
            if (VoiceRootTab == null) return;
            VoiceRootTab.BackColor = Palette.Bg;
            if (VoiceColumn != null) VoiceColumn.BackColor = Palette.Bg;

            if (VoicePageTitleLbl != null)
            {
                VoicePageTitleLbl.ForeColor = Palette.Text;
                VoicePageTitleLbl.BackColor = Palette.Bg;
            }
            if (VoicePageSubLbl != null)
            {
                VoicePageSubLbl.ForeColor = Palette.Muted;
                VoicePageSubLbl.BackColor = Palette.Bg;
            }
            if (VoicePageDivider != null) VoicePageDivider.BackColor = Palette.Border;

            if (VoiceDirtyBar != null)
            {
                VoiceDirtyBar.FillColor = Palette.WarnBg;
                VoiceDirtyBar.BackColor = Palette.WarnBg;
                VoiceDirtyBar.BorderColor = Palette.Warn;
                VoiceDirtyBar.CornerRadius = Palette.ControlRadius;
                if (VoiceDirtyLbl != null)
                {
                    VoiceDirtyLbl.ForeColor = Palette.Warn;
                    VoiceDirtyLbl.BackColor = Palette.WarnBg;
                }
                VoiceDirtyBar.Invalidate();
            }

            if (VoiceTriggersSection != null) VoiceTriggersSection.ApplyPalette(Palette);
            if (VoiceProxToggle != null) VoiceProxToggle.ApplyPalette(Palette);
            if (VoiceProxDescLbl != null) { VoiceProxDescLbl.ForeColor = Palette.Muted; VoiceProxDescLbl.BackColor = Palette.Card; }
            if (VoiceHotkeyToggle != null) VoiceHotkeyToggle.ApplyPalette(Palette);
            if (VoiceHotkeyDescLbl != null) { VoiceHotkeyDescLbl.ForeColor = Palette.Muted; VoiceHotkeyDescLbl.BackColor = Palette.Card; }
            if (VoiceTriggersDiv1 != null) VoiceTriggersDiv1.BackColor = Palette.Border;
            if (VoiceBtButtonToggle != null) VoiceBtButtonToggle.ApplyPalette(Palette);
            if (VoiceBtButtonDescLbl != null) { VoiceBtButtonDescLbl.ForeColor = Palette.Muted; VoiceBtButtonDescLbl.BackColor = Palette.Card; }
            if (VoiceGamepadToggle != null) VoiceGamepadToggle.ApplyPalette(Palette);
            if (VoiceGamepadDescLbl != null) { VoiceGamepadDescLbl.ForeColor = Palette.Muted; VoiceGamepadDescLbl.BackColor = Palette.Card; }
            if (VoiceTriggersDiv2 != null) VoiceTriggersDiv2.BackColor = Palette.Border;
            if (VoiceWhisperRamToggle != null) VoiceWhisperRamToggle.ApplyPalette(Palette);
            if (VoiceWhisperRamDescLbl != null) { VoiceWhisperRamDescLbl.ForeColor = Palette.Muted; VoiceWhisperRamDescLbl.BackColor = Palette.Card; }

            if (VoiceGuideSection != null) VoiceGuideSection.ApplyPalette(Palette);
            if (VoiceGuideSearchHost != null) VoiceGuideSearchHost.ApplyPalette(Palette);
            if (VoiceGuideSearchInner != null) VoiceGuideSearchInner.BackColor = Palette.Input;
            if (VoiceGuideSearchBox != null) { VoiceGuideSearchBox.BackColor = Palette.Input; VoiceGuideSearchBox.ForeColor = Palette.Text; }
            if (VoiceGuideSearchCueLbl != null) { VoiceGuideSearchCueLbl.BackColor = Palette.Input; VoiceGuideSearchCueLbl.ForeColor = Palette.Muted; }
            if (VoiceGuideViewport != null) VoiceGuideViewport.BackColor = Palette.Card;
            if (VoiceGuideEmptyLbl != null) { VoiceGuideEmptyLbl.ForeColor = Palette.Muted; VoiceGuideEmptyLbl.BackColor = Palette.Card; }
            if (VoiceTipLbl != null) { VoiceTipLbl.ForeColor = Palette.Muted; VoiceTipLbl.BackColor = Palette.Card; }
            UpdateVoiceCategoryTabs();

            for (int i = 0; i < VoiceCategories.Count; i++)
            {
                VoiceCategoryBlock block = VoiceCategories[i];
                Color badgeBg = block.WorksOffline ? Palette.OkBg : (block.IsWarnBadge ? Palette.WarnBg : Palette.Card);
                Color badgeBorder = block.WorksOffline ? Palette.Ok : (block.IsWarnBadge ? Palette.Warn : Palette.BorderStrong);
                Color badgeFg = block.WorksOffline ? Palette.Ok : (block.IsWarnBadge ? Palette.Warn : Palette.TextSecondary);
                Color accentBarColor = block.WorksOffline ? Palette.Ok : (block.IsWarnBadge ? Palette.Warn : Palette.Accent);

                block.Container.BackColor = Palette.Elevated;
                block.Container.FillColor = Palette.Elevated;
                block.Container.BorderColor = Palette.Border;
                block.Container.CornerRadius = Palette.ControlRadius;
                block.Container.Invalidate();

                if (block.AccentBar != null) block.AccentBar.BackColor = accentBarColor;
                block.TitleLbl.ForeColor = Palette.Text;
                block.TitleLbl.BackColor = Palette.Elevated;

                block.BadgeCard.BackColor = badgeBg;
                block.BadgeCard.FillColor = badgeBg;
                block.BadgeCard.BorderColor = badgeBorder;
                block.BadgeCard.BorderThickness = 1;
                block.BadgeCard.CornerRadius = Palette.ControlRadius;
                block.BadgeCard.Invalidate();

                if (block.BadgeLbl != null)
                {
                    block.BadgeLbl.ForeColor = badgeFg;
                    block.BadgeLbl.BackColor = badgeBg;
                }
                if (block.HeaderDiv != null) block.HeaderDiv.BackColor = Palette.Border;

                for (int r = 0; r < block.Rows.Count; r++)
                {
                    VoiceCommandRow row = block.Rows[r];
                    row.ActionLbl.ForeColor = Palette.Text;
                    row.ActionLbl.BackColor = Palette.Elevated;
                    row.ExamplesLbl.ForeColor = Palette.TextSecondary;
                    row.ExamplesLbl.BackColor = Palette.Elevated;
                }
            }

            LayoutVoiceView();
        }
    }
}
