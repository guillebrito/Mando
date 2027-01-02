using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Mando
{
    // ==================== TAB 3: SIMULADOR DEMO ====================
    partial class StatusForm : Form
    {
        private Panel DemoRootTab;
        private Panel DemoColumn;
        private Label DemoTitleLbl;
        private Label DemoSubLbl;
        private Panel DemoHeaderDiv;

        private CardPanel DemoStateCard;
        private CardPanel DemoStateBadge;
        private Label DemoStateBadgeLbl;
        private FlatToggle DemoModeToggle;
        private Panel DemoStateDiv;
        private Label DemoFeedbackLbl;

        private CardPanel DemoEventsCard;
        private Label DemoEventsHeadingLbl;
        private Label DemoEventsHintLbl;
        private Label DemoGroupFutbolLbl;
        private FlowLayoutPanel DemoGroupFutbolFlow;
        private Panel DemoEventsDiv1;
        private Label DemoGroupGamesLbl;
        private FlowLayoutPanel DemoGroupGamesFlow;
        private Panel DemoEventsDiv2;
        private Label DemoGroupControlLbl;

        private FlatButton DemoGoalBtn;
        private FlatButton DemoYellowBtn;
        private FlatButton DemoRedBtn;
        private FlatButton DemoFinalBtn;
        private FlatButton DemoGameStartBtn;
        private FlatButton DemoGameEndBtn;
        private FlatButton DemoDiscordVoiceBtn;
        private FlatButton DemoDiscordDeafenBtn;
        private FlatButton DemoResetBtn;

        private List<FlatButton> DemoAllButtons = new List<FlatButton>();
        private CollapsibleSection DemoSummarySection;
        private Label DemoSummaryBodyLbl;

        private bool SuppressDemoEvent = false;
        private int LastSyncedDemoBadgeState = -1;

        private void BuildTabDemo(Panel tab)
        {
            DemoRootTab = tab;
            DemoRootTab.AutoScroll = true;
            DemoRootTab.BackColor = Palette.Bg;
            DemoRootTab.Padding = new Padding(0);
            DemoAllButtons.Clear();

            DemoColumn = new Panel();
            DemoColumn.Location = new Point(20, 14);
            DemoColumn.Size = new Size(760, 520);
            DemoColumn.BackColor = Color.Transparent;
            DemoRootTab.Controls.Add(DemoColumn);

            // --- Page header ---
            DemoTitleLbl = new Label();
            DemoTitleLbl.Text = "Simulador Demo";
            DemoTitleLbl.Font = DisplayFont;
            DemoTitleLbl.ForeColor = Palette.Text;
            DemoTitleLbl.AutoSize = true;
            DemoColumn.Controls.Add(DemoTitleLbl);

            DemoSubLbl = new Label();
            DemoSubLbl.Text = "Probá telemetría, voz en Discord, música y partidos en vivo sin tocar datos reales.";
            DemoSubLbl.Font = MetaFont;
            DemoSubLbl.ForeColor = Palette.Muted;
            DemoSubLbl.AutoSize = false;
            DemoColumn.Controls.Add(DemoSubLbl);

            DemoHeaderDiv = new Panel();
            DemoHeaderDiv.Height = 1;
            DemoHeaderDiv.BackColor = Palette.Border;
            DemoColumn.Controls.Add(DemoHeaderDiv);

            // --- Card 1: Estado del simulador (compact 96px) ---
            DemoStateCard = new CardPanel();
            DemoStateCard.CornerRadius = Palette.CardRadius;
            DemoStateCard.BorderThickness = 1;
            DemoStateCard.BackColor = Palette.Card;
            DemoStateCard.FillColor = Palette.Card;
            DemoStateCard.BorderColor = Palette.Border;
            DemoColumn.Controls.Add(DemoStateCard);

            DemoStateBadge = new CardPanel();
            DemoStateBadge.CornerRadius = Palette.ControlRadius;
            DemoStateBadge.BorderThickness = 0;
            DemoStateBadge.Size = new Size(76, 22);
            DemoStateCard.Controls.Add(DemoStateBadge);

            DemoStateBadgeLbl = new Label();
            DemoStateBadgeLbl.Dock = DockStyle.Fill;
            DemoStateBadgeLbl.Font = MetaBoldFont;
            DemoStateBadgeLbl.TextAlign = ContentAlignment.MiddleCenter;
            DemoStateBadge.Controls.Add(DemoStateBadgeLbl);

            DemoModeToggle = new FlatToggle();
            DemoModeToggle.LabelText = "Activar Modo Demo / Simulador";
            DemoModeToggle.Font = BodyBoldFont;
            DemoModeToggle.ApplyPalette(Palette);
            DemoModeToggle.SetCheckedSilent(DemoSimulator.Enabled);
            DemoModeToggle.CheckedChanged += delegate
            {
                if (SuppressDemoEvent) return;
                bool on = DemoModeToggle.Checked;
                DemoSimulator.SetEnabled(on);
                AppConfig.DemoMode = on;
                AppConfig.Save(Program.BaseDir);
                SyncDemoUi();
                if (DemoFeedbackLbl != null)
                {
                    DemoFeedbackLbl.Text = on
                        ? "Modo Demo activado. El celular muestra datos simulados."
                        : "Modo Demo desactivado. Volvió a telemetría real.";
                }
            };
            DemoStateCard.Controls.Add(DemoModeToggle);

            DemoStateDiv = new Panel();
            DemoStateDiv.Height = 1;
            DemoStateDiv.BackColor = Palette.Border;
            DemoStateCard.Controls.Add(DemoStateDiv);

            DemoFeedbackLbl = new Label();
            DemoFeedbackLbl.Font = BodyFont;
            DemoFeedbackLbl.ForeColor = Palette.TextSecondary;
            DemoFeedbackLbl.BackColor = Palette.Card;
            DemoFeedbackLbl.AutoSize = false;
            DemoFeedbackLbl.Text = DemoSimulator.Enabled
                ? "Simulador activo. Podés disparar eventos de prueba."
                : "Simulador inactivo. Activá el modo Demo o dispará un evento.";
            DemoStateCard.Controls.Add(DemoFeedbackLbl);

            // --- Card 2: Eventos de prueba (3 compact sub-rows separated by 1px dividers) ---
            DemoEventsCard = new CardPanel();
            DemoEventsCard.CornerRadius = Palette.CardRadius;
            DemoEventsCard.BorderThickness = 1;
            DemoEventsCard.BackColor = Palette.Card;
            DemoEventsCard.FillColor = Palette.Card;
            DemoEventsCard.BorderColor = Palette.Border;
            DemoColumn.Controls.Add(DemoEventsCard);

            DemoEventsHeadingLbl = new Label();
            DemoEventsHeadingLbl.Text = "EVENTOS DE PRUEBA";
            DemoEventsHeadingLbl.Font = MetaBoldFont;
            DemoEventsHeadingLbl.ForeColor = Palette.Muted;
            DemoEventsHeadingLbl.BackColor = Palette.Card;
            DemoEventsHeadingLbl.AutoSize = true;
            DemoEventsCard.Controls.Add(DemoEventsHeadingLbl);

            DemoEventsHintLbl = new Label();
            DemoEventsHintLbl.Text = "Si el simulador está apagado, se activa automáticamente al disparar un evento.";
            DemoEventsHintLbl.Font = MetaFont;
            DemoEventsHintLbl.ForeColor = Palette.Muted;
            DemoEventsHintLbl.BackColor = Palette.Card;
            DemoEventsHintLbl.TextAlign = ContentAlignment.MiddleRight;
            DemoEventsHintLbl.AutoSize = false;
            DemoEventsCard.Controls.Add(DemoEventsHintLbl);

            // Sub-row 1: Fútbol
            DemoGroupFutbolLbl = MakeDemoGroupLabel("Fútbol");
            DemoEventsCard.Controls.Add(DemoGroupFutbolLbl);

            DemoGroupFutbolFlow = MakeDemoFlow();
            DemoGoalBtn = MakeDemoActionButton("+ Gol", "primary", 86);
            DemoGoalBtn.Click += delegate { TriggerDemoEvent("goal"); };
            DemoYellowBtn = MakeDemoActionButton("Amarilla", "secondary", 92);
            DemoYellowBtn.Click += delegate { TriggerDemoEvent("yellow"); };
            DemoRedBtn = MakeDemoActionButton("Roja", "secondary", 80);
            DemoRedBtn.Click += delegate { TriggerDemoEvent("red"); };
            DemoFinalBtn = MakeDemoActionButton("Final", "secondary", 80);
            DemoFinalBtn.Click += delegate { TriggerDemoEvent("final"); };
            DemoGroupFutbolFlow.Controls.Add(DemoGoalBtn);
            DemoGroupFutbolFlow.Controls.Add(DemoYellowBtn);
            DemoGroupFutbolFlow.Controls.Add(DemoRedBtn);
            DemoGroupFutbolFlow.Controls.Add(DemoFinalBtn);
            DemoEventsCard.Controls.Add(DemoGroupFutbolFlow);

            DemoEventsDiv1 = new Panel();
            DemoEventsDiv1.Height = 1;
            DemoEventsDiv1.BackColor = Palette.Border;
            DemoEventsCard.Controls.Add(DemoEventsDiv1);

            // Sub-row 2: Juegos y Discord
            DemoGroupGamesLbl = MakeDemoGroupLabel("Juegos y Discord");
            DemoEventsCard.Controls.Add(DemoGroupGamesLbl);

            DemoGroupGamesFlow = MakeDemoFlow();
            DemoGameStartBtn = MakeDemoActionButton("Iniciar juego", "secondary", 112);
            DemoGameStartBtn.Click += delegate { TriggerDemoEvent("game_start"); };
            DemoGameEndBtn = MakeDemoActionButton("Fin de juego", "secondary", 112);
            DemoGameEndBtn.Click += delegate { TriggerDemoEvent("game_end"); };
            DemoDiscordVoiceBtn = MakeDemoActionButton("Voz Discord", "secondary", 110);
            DemoDiscordVoiceBtn.Click += delegate { TriggerDemoEvent("discord_voice"); };
            DemoDiscordDeafenBtn = MakeDemoActionButton("Ensordecer", "secondary", 106);
            DemoDiscordDeafenBtn.Click += delegate { TriggerDemoEvent("discord_deafen"); };
            DemoGroupGamesFlow.Controls.Add(DemoGameStartBtn);
            DemoGroupGamesFlow.Controls.Add(DemoGameEndBtn);
            DemoGroupGamesFlow.Controls.Add(DemoDiscordVoiceBtn);
            DemoGroupGamesFlow.Controls.Add(DemoDiscordDeafenBtn);
            DemoEventsCard.Controls.Add(DemoGroupGamesFlow);

            DemoEventsDiv2 = new Panel();
            DemoEventsDiv2.Height = 1;
            DemoEventsDiv2.BackColor = Palette.Border;
            DemoEventsCard.Controls.Add(DemoEventsDiv2);

            // Sub-row 3: Control (inline label + button)
            DemoGroupControlLbl = MakeDemoGroupLabel("Control del simulador");
            DemoEventsCard.Controls.Add(DemoGroupControlLbl);

            DemoResetBtn = MakeDemoActionButton("Reiniciar Demo", "danger", 132);
            DemoResetBtn.Click += delegate { TriggerDemoEvent("reset"); };
            DemoEventsCard.Controls.Add(DemoResetBtn);

            // --- Section 3: Collapsible summary (collapsed by default) ---
            DemoSummarySection = MakeCollapsibleSection(
                DemoColumn,
                "Qué incluye la simulación",
                "Telemetría, Discord voz, Fútbol en vivo, Clima y Reproductor",
                104,
                false
            );
            DemoSummarySection.ExpandedChanged += delegate { LayoutDemoTab(); };

            DemoSummaryBodyLbl = new Label();
            DemoSummaryBodyLbl.Text =
                "• Telemetría animada: CPU, GPU, RAM, VRAM y FPS (95–145) en Cyberpunk 2077. \"Fin de juego\" abre el resumen post-sesión.\r\n" +
                "• Discord voz: canales frecuentes (Squad Noche, Ranked CS2, AFK / Chill) con 3 integrantes turnándose para hablar.\r\n" +
                "• Fútbol en vivo: Boca vs River (goles, tarjetas, cambios y penal errado), San Martín (T) vs Belgrano, Argentina vs Brasil y más.\r\n" +
                "• Clima en Tucumán con pronóstico por hora y canción activa en el reproductor.";
            DemoSummaryBodyLbl.Font = MetaFont;
            DemoSummaryBodyLbl.ForeColor = Palette.Muted;
            DemoSummaryBodyLbl.BackColor = Palette.Card;
            DemoSummaryBodyLbl.AutoSize = false;
            DemoSummarySection.BodyPanel.Controls.Add(DemoSummaryBodyLbl);

            DemoRootTab.Resize += delegate { LayoutDemoTab(); };

            UpdateDemoStateBadge(DemoSimulator.Enabled);
            ApplyDemoTheme();
            LayoutDemoTab();
        }

        private Label MakeDemoGroupLabel(string text)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = BodyBoldFont;
            lbl.ForeColor = Palette.Text;
            lbl.BackColor = Palette.Card;
            lbl.AutoSize = true;
            return lbl;
        }

        private FlowLayoutPanel MakeDemoFlow()
        {
            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.BackColor = Palette.Card;
            flow.WrapContents = true;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.AutoSize = false;
            flow.Margin = new Padding(0);
            flow.Padding = new Padding(0);
            return flow;
        }

        private FlatButton MakeDemoActionButton(string text, string variant, int width)
        {
            FlatButton btn = new FlatButton();
            btn.Text = text;
            btn.Variant = variant;
            btn.Font = (variant == "primary" || variant == "danger") ? BodyBoldFont : BodyFont;
            Size measured = TextRenderer.MeasureText(text, btn.Font);
            btn.Size = new Size(Math.Max(width, measured.Width + 22), 32);
            btn.Margin = new Padding(0, 0, 8, 6);
            btn.Cursor = Cursors.Hand;
            btn.ApplyPalette(Palette);
            DemoAllButtons.Add(btn);
            return btn;
        }

        private void LayoutDemoTab()
        {
            if (DemoRootTab == null || DemoColumn == null) return;
            int pad = 20;
            int availW = DemoRootTab.ClientSize.Width - pad * 2;
            if (availW < 640) availW = 640;
            int colW = Math.Min(860, availW);

            DemoColumn.SuspendLayout();
            try
            {
                DemoColumn.Location = new Point(pad + DemoRootTab.AutoScrollPosition.X, 8 + DemoRootTab.AutoScrollPosition.Y);
                DemoColumn.Width = colW;

                int y = 0;

                // Header
                DemoTitleLbl.Location = new Point(0, y);
                y = Math.Max(34, DemoTitleLbl.PreferredHeight + 1);
                DemoSubLbl.Location = new Point(0, y);
                DemoSubLbl.Size = new Size(colW, 18);
                y += 21;

                DemoHeaderDiv.Location = new Point(0, y);
                DemoHeaderDiv.Size = new Size(colW, 1);
                y += 12;

                // Card 1: Estado del simulador
                int cardPad = 18;
                int innerW = colW - cardPad * 2;
                DemoStateCard.Location = new Point(0, y);
                DemoStateCard.Width = colW;

                DemoModeToggle.Location = new Point(cardPad, 12);
                DemoModeToggle.Size = new Size(Math.Max(220, innerW - DemoStateBadge.Width - 12), 26);
                DemoStateBadge.Location = new Point(colW - cardPad - DemoStateBadge.Width, 14);

                DemoStateDiv.Location = new Point(cardPad, 46);
                DemoStateDiv.Size = new Size(innerW, 1);

                int fbH = Math.Max(20, MeasureWrappedHeight(DemoFeedbackLbl.Text, BodyFont, innerW) + 2);
                DemoFeedbackLbl.Location = new Point(cardPad, 55);
                DemoFeedbackLbl.Size = new Size(innerW, fbH);

                DemoStateCard.Height = 55 + fbH + 12;
                y += DemoStateCard.Height + 12;

                // Card 2: Eventos de prueba
                DemoEventsCard.Location = new Point(0, y);
                DemoEventsCard.Width = colW;

                int ey = 12;
                DemoEventsHeadingLbl.Location = new Point(cardPad, ey + 2);
                int hintX = cardPad + DemoEventsHeadingLbl.PreferredWidth + 12;
                DemoEventsHintLbl.Location = new Point(hintX, ey + 1);
                DemoEventsHintLbl.Size = new Size(Math.Max(160, colW - cardPad - hintX), 18);
                ey += 26;

                ey = LayoutDemoEventGroup(DemoGroupFutbolLbl, DemoGroupFutbolFlow, cardPad, innerW, ey);
                DemoEventsDiv1.Location = new Point(cardPad, ey);
                DemoEventsDiv1.Size = new Size(innerW, 1);
                ey += 10;

                ey = LayoutDemoEventGroup(DemoGroupGamesLbl, DemoGroupGamesFlow, cardPad, innerW, ey);
                DemoEventsDiv2.Location = new Point(cardPad, ey);
                DemoEventsDiv2.Size = new Size(innerW, 1);
                ey += 10;

                DemoGroupControlLbl.Location = new Point(cardPad, ey + 6);
                DemoResetBtn.Location = new Point(colW - cardPad - DemoResetBtn.Width, ey);
                ey += DemoResetBtn.Height + 12;

                DemoEventsCard.Height = ey;
                y += DemoEventsCard.Height + 12;

                // Section 3: Collapsible summary
                if (DemoSummarySection != null)
                {
                    int sumTextW = Math.Max(240, colW - 34);
                    int sumH = MeasureWrappedHeight(DemoSummaryBodyLbl.Text, MetaFont, sumTextW) + 6;
                    DemoSummaryBodyLbl.SetBounds(16, 10, sumTextW, sumH);
                    DemoSummarySection.BodyHeight = sumH + 18;
                    int secH = DemoSummarySection.GetPreferredHeight();
                    DemoSummarySection.SetBounds(0, y, colW, secH);
                    y += secH + 12;
                }

                DemoColumn.Height = y;
            }
            finally
            {
                DemoColumn.ResumeLayout(true);
            }
            SyncTabScrollReset(DemoRootTab, 8 + DemoColumn.Height);
        }

        private int LayoutDemoEventGroup(Label lbl, FlowLayoutPanel flow, int cardPad, int innerW, int startY)
        {
            lbl.Location = new Point(cardPad, startY);
            int y = startY + lbl.PreferredHeight + 5;

            int rows = 1;
            int rowX = 0;
            int maxBtnH = 32;
            for (int i = 0; i < flow.Controls.Count; i++)
            {
                Control c = flow.Controls[i];
                int bw = c.Width + c.Margin.Horizontal;
                if (rowX > 0 && rowX + bw > innerW)
                {
                    rows++;
                    rowX = 0;
                }
                rowX += bw;
                if (c.Height > maxBtnH) maxBtnH = c.Height;
            }
            int flowH = rows * (maxBtnH + 6);
            flow.Location = new Point(cardPad, y);
            flow.Size = new Size(innerW, flowH);
            return y + flowH + 4;
        }

        private static int MeasureWrappedHeight(string text, Font font, int maxWidth)
        {
            if (string.IsNullOrEmpty(text) || font == null || maxWidth <= 20) return 18;
            Size s = TextRenderer.MeasureText(text, font, new Size(maxWidth, 1000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            return Math.Max(18, s.Height);
        }

        private void UpdateDemoStateBadge(bool on)
        {
            if (DemoStateBadge == null || DemoStateBadgeLbl == null) return;
            int stateVal = on ? 1 : 0;
            if (LastSyncedDemoBadgeState == stateVal) return;
            LastSyncedDemoBadgeState = stateVal;
            Color bg = on ? Palette.OkBg : Palette.Elevated;
            DemoStateBadge.BackColor = bg;
            DemoStateBadge.FillColor = bg;
            DemoStateBadge.BorderColor = on ? Palette.Ok : Palette.Border;
            DemoStateBadge.BorderThickness = on ? 1 : 0;
            DemoStateBadge.CornerRadius = Palette.ControlRadius;
            DemoStateBadgeLbl.Text = on ? "Activo" : "Inactivo";
            DemoStateBadgeLbl.ForeColor = on ? Palette.Ok : Palette.Muted;
            DemoStateBadgeLbl.BackColor = bg;
            DemoStateBadge.Invalidate();
        }

        private void SyncDemoTabToggle(bool on)
        {
            if (DemoModeToggle != null)
            {
                SuppressDemoEvent = true;
                try
                {
                    DemoModeToggle.SetCheckedSilent(on);
                }
                finally
                {
                    SuppressDemoEvent = false;
                }
            }
            UpdateDemoStateBadge(on);
        }

        private void ApplyDemoTheme()
        {
            if (DemoRootTab == null) return;
            DemoRootTab.BackColor = Palette.Bg;

            if (DemoTitleLbl != null) DemoTitleLbl.ForeColor = Palette.Text;
            if (DemoSubLbl != null) DemoSubLbl.ForeColor = Palette.Muted;
            if (DemoHeaderDiv != null) DemoHeaderDiv.BackColor = Palette.Border;

            if (DemoStateCard != null)
            {
                DemoStateCard.BackColor = Palette.Card;
                DemoStateCard.FillColor = Palette.Card;
                DemoStateCard.BorderColor = Palette.Border;
                DemoStateCard.CornerRadius = Palette.CardRadius;
                DemoStateCard.Invalidate();
            }
            if (DemoModeToggle != null)
            {
                DemoModeToggle.ApplyPalette(Palette);
            }
            if (DemoStateDiv != null) DemoStateDiv.BackColor = Palette.Border;
            if (DemoFeedbackLbl != null)
            {
                DemoFeedbackLbl.ForeColor = Palette.TextSecondary;
                DemoFeedbackLbl.BackColor = Palette.Card;
            }

            if (DemoEventsCard != null)
            {
                DemoEventsCard.BackColor = Palette.Card;
                DemoEventsCard.FillColor = Palette.Card;
                DemoEventsCard.BorderColor = Palette.Border;
                DemoEventsCard.CornerRadius = Palette.CardRadius;
                DemoEventsCard.Invalidate();
            }
            if (DemoEventsHeadingLbl != null)
            {
                DemoEventsHeadingLbl.ForeColor = Palette.Muted;
                DemoEventsHeadingLbl.BackColor = Palette.Card;
            }
            if (DemoEventsHintLbl != null)
            {
                DemoEventsHintLbl.ForeColor = Palette.Muted;
                DemoEventsHintLbl.BackColor = Palette.Card;
            }
            if (DemoGroupFutbolLbl != null) { DemoGroupFutbolLbl.ForeColor = Palette.Text; DemoGroupFutbolLbl.BackColor = Palette.Card; }
            if (DemoGroupGamesLbl != null) { DemoGroupGamesLbl.ForeColor = Palette.Text; DemoGroupGamesLbl.BackColor = Palette.Card; }
            if (DemoGroupControlLbl != null) { DemoGroupControlLbl.ForeColor = Palette.Text; DemoGroupControlLbl.BackColor = Palette.Card; }
            if (DemoGroupFutbolFlow != null) DemoGroupFutbolFlow.BackColor = Palette.Card;
            if (DemoGroupGamesFlow != null) DemoGroupGamesFlow.BackColor = Palette.Card;
            if (DemoEventsDiv1 != null) DemoEventsDiv1.BackColor = Palette.Border;
            if (DemoEventsDiv2 != null) DemoEventsDiv2.BackColor = Palette.Border;

            for (int i = 0; i < DemoAllButtons.Count; i++)
            {
                DemoAllButtons[i].ApplyPalette(Palette);
            }

            if (DemoSummarySection != null) DemoSummarySection.ApplyPalette(Palette);
            if (DemoSummaryBodyLbl != null)
            {
                DemoSummaryBodyLbl.ForeColor = Palette.Muted;
                DemoSummaryBodyLbl.BackColor = Palette.Card;
            }

            LastSyncedDemoBadgeState = -1;
            UpdateDemoStateBadge(DemoSimulator.Enabled);
        }

        private void TriggerDemoEvent(string eventType)
        {
            if (!DemoSimulator.Enabled)
            {
                DemoSimulator.SetEnabled(true);
                AppConfig.DemoMode = true;
                AppConfig.Save(Program.BaseDir);
                SyncDemoUi();
            }
            string res = DemoSimulator.TriggerEvent(eventType);
            string msg = AppConfig.ExtractJsonString(res, "message");
            if (string.IsNullOrEmpty(msg)) msg = res;
            if (DemoFeedbackLbl != null)
            {
                DemoFeedbackLbl.Text = string.IsNullOrEmpty(msg)
                    ? ("Evento '" + eventType + "' disparado.")
                    : msg;
                LayoutDemoTab();
            }
        }
    }
}
