using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace Nootes
{
    internal class MainForm : Form
    {
        private const int BaseW = 352;
        private const int BaseH = 560;
        private const int BaseHeader = 56;

        private readonly AppContext app;
        private readonly Section section;
        private float s = 1f;
        private int headerH;

        private Font fTitle;
        private Font fSub;
        private Font fCard;
        private Font fMeta;
        private Font fMetaBold;
        private Font fToast;
        private Font fEmpty;
        private Font fEmptySmall;

        private int lineCard;
        private int lineMeta;
        private int scroll;
        private bool dirty = true;
        private readonly List<CardHit> cards = new List<CardHit>();
        private int totalContent;
        private int maxScroll;
        private RectangleF emptyRect;
        private RectangleF scrollTrack;
        private RectangleF scrollThumb;
        private RectangleF toastRect;
        private bool toastVisible;
        private Note toastNote;
        private string toastMessage = "";
        private readonly Dictionary<string, DateTime> animating = new Dictionary<string, DateTime>();

        private readonly System.Windows.Forms.Timer clockTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer toastTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer();

        private int hoverHeader = -1;
        private int pressedHeader = -1;
        private string hoverCardId;
        private string pressedCardId;
        private string pressedCheckId;
        private bool hoverCheckOn;
        private bool hoverEmpty;
        private bool pressedEmpty;
        private bool dragging;
        private bool dragMoved;
        private Point dragScreenStart;
        private Point dragFormStart;
        private bool thumbDragging;
        private int thumbDragOffset;
        private bool compact;
        private int expandedHeight;
        private bool suppressResize;
        private ContextMenuStrip menu;
        private Note menuNote;
        private ToolStripMenuItem menuMove;
        private Font fMenu;
        private TextBox titleEdit;
        private bool titleEditing;
        private ContextMenuStrip sectionMenu;
        private RectangleF titleRect;
        private RectangleF sectionMenuRect;
        private RectangleF sectionDotRect;
        private bool hoverTitle;
        private bool hoverSectionMenu;
        private bool hoverSectionDot;
        private bool pressedTitle;
        private bool timersStopped;
        private readonly Dictionary<int, Image> swatches = new Dictionary<int, Image>();
        private Icon windowIcon;

        public MainForm(AppContext app, Section section)
        {
            this.app = app;
            this.section = section;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            BackColor = Palette.Window;
            Text = "便签 · Nootes";
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
        }

        public Section Section
        {
            get { return section; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.RoundCorners(Handle);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            s = Ui.Scale();
            headerH = P(BaseHeader);
            MakeFonts();

            compact = section.Compact;

            PlaceWindow();
            ApplyCompactHeight();
            TopMost = section.TopMost;
            MakeMenu();
            UpdateCaption();

            try
            {
                windowIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                Icon = windowIcon;
            }
            catch
            {
            }

            clockTimer.Interval = 20000;
            clockTimer.Tick += delegate
            {
                dirty = true;
                Invalidate();
            };
            clockTimer.Start();

            toastTimer.Interval = 4600;
            toastTimer.Tick += delegate
            {
                toastTimer.Stop();
                toastVisible = false;
                toastNote = null;
                Invalidate();
            };

            animTimer.Interval = 15;
            animTimer.Tick += delegate { OnAnimTick(); };

            dirty = true;
        }

        private int P(float value)
        {
            return (int)Math.Round(value * s);
        }

        private float F(float value)
        {
            return value * s;
        }

        private void MakeFonts()
        {
            fTitle = new Font("Microsoft YaHei UI", F(17.5f), FontStyle.Bold, GraphicsUnit.Pixel);
            fSub = new Font("Microsoft YaHei UI", F(11.5f), FontStyle.Regular, GraphicsUnit.Pixel);
            fCard = new Font("Microsoft YaHei UI", F(13.5f), FontStyle.Regular, GraphicsUnit.Pixel);
            fMeta = new Font("Microsoft YaHei UI", F(11.2f), FontStyle.Regular, GraphicsUnit.Pixel);
            fMetaBold = new Font("Microsoft YaHei UI", F(11.2f), FontStyle.Bold, GraphicsUnit.Pixel);
            fToast = new Font("Microsoft YaHei UI", F(12f), FontStyle.Regular, GraphicsUnit.Pixel);
            fEmpty = new Font("Microsoft YaHei UI", F(14f), FontStyle.Bold, GraphicsUnit.Pixel);
            fEmptySmall = new Font("Microsoft YaHei UI", F(11.5f), FontStyle.Regular, GraphicsUnit.Pixel);
            fMenu = new Font("Microsoft YaHei UI", F(12.5f), FontStyle.Regular, GraphicsUnit.Pixel);

            lineCard = TextRenderer.MeasureText("测Ag", fCard, new Size(2000, 200),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
            lineMeta = TextRenderer.MeasureText("测Ag", fMeta, new Size(2000, 200),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
            if (lineCard < 8) lineCard = 8;
            if (lineMeta < 8) lineMeta = 8;
        }

        private void PlaceWindow()
        {
            Rectangle r;
            if (section.Width >= P(250) && section.Height >= P(200))
            {
                r = new Rectangle(section.X, section.Y, section.Width, section.Height);
                if (!Screen.AllScreens.Any(delegate (Screen sc) { return sc.WorkingArea.IntersectsWith(r); }))
                {
                    r = app.SuggestBounds(this);
                }
                else
                {
                    r = app.ClampBounds(r);
                }
            }
            else
            {
                r = app.SuggestBounds(this);
            }

            expandedHeight = r.Height;
            Bounds = r;
        }

        private void ApplyCompactHeight()
        {
            if (compact)
            {
                MinimumSize = new Size(P(250), headerH);
                Height = headerH;
            }
            else
            {
                MinimumSize = new Size(P(270), P(220));
                Height = expandedHeight;
            }
        }

        private Color AccentColor
        {
            get { return Palette.SectionColor(section.ColorIndex); }
        }

        private Color WindowTint
        {
            get { return Draw.Mix(Palette.Window, AccentColor, 0.07); }
        }

        private Color BorderTint
        {
            get { return Draw.Mix(AccentColor, Palette.WindowBorder, 0.25); }
        }

        private void UpdateCaption()
        {
            string name = string.IsNullOrEmpty(section.Name) ? "便签" : section.Name;
            Text = name == "Nootes" ? "Nootes" : name + " · Nootes";
        }

        public void CaptureState()
        {
            if (IsDisposed) return;
            if (WindowState == FormWindowState.Normal)
            {
                section.X = Left;
                section.Y = Top;
                section.Width = Width;
                section.Height = compact ? expandedHeight : Height;
            }
            section.TopMost = TopMost;
            section.Compact = compact;
        }

        public void ActivateWindow()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            BringToFront();
            Activate();
        }

        public void RefreshNotes()
        {
            dirty = true;
            Invalidate();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            app.SetActive(this);
        }

        private void MakeMenu()
        {
            menu = new ContextMenuStrip();
            menu.Font = fMenu;
            menu.ImageScalingSize = new Size(P(16), P(16));
            menu.ShowImageMargin = true;

            ToolStripMenuItem edit = new ToolStripMenuItem("编辑");
            edit.Click += delegate { if (menuNote != null) EditNote(menuNote); };

            ToolStripMenuItem copy = new ToolStripMenuItem("复制内容");
            copy.Click += delegate
            {
                if (menuNote == null) return;
                try
                {
                    Clipboard.SetText(menuNote.Text ?? "");
                }
                catch
                {
                }
            };

            menuMove = new ToolStripMenuItem("移动到分区");

            ToolStripMenuItem del = new ToolStripMenuItem("删除");
            del.ForeColor = Palette.Danger;
            del.Click += delegate { if (menuNote != null) DeleteNote(menuNote); };

            menu.Items.Add(edit);
            menu.Items.Add(copy);
            menu.Items.Add(menuMove);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(del);

            menu.Opening += delegate { PopulateMoveMenu(); };
        }

        private void PopulateMoveMenu()
        {
            if (menuMove == null) return;
            menuMove.DropDownItems.Clear();

            bool any = false;
            foreach (Section target in app.Store.Sections)
            {
                if (target.Id == section.Id) continue;
                any = true;

                Section destination = target;
                string label = target.Name + (target.Notes.Count > 0 ? "  (" + target.Notes.Count + ")" : "");
                ToolStripMenuItem item = new ToolStripMenuItem(label, Swatch(target.ColorIndex));
                item.Click += delegate
                {
                    Note moving = menuNote;
                    if (moving == null) return;
                    section.Notes.RemoveAll(delegate (Note n) { return n.Id == moving.Id; });
                    destination.Notes.Add(moving);
                    app.Save();
                    app.RefreshSection(destination.Id);
                    dirty = true;
                    Invalidate();
                };
                menuMove.DropDownItems.Add(item);
            }

            if (!any)
            {
                ToolStripMenuItem none = new ToolStripMenuItem("（没有其他分区）");
                none.Enabled = false;
                menuMove.DropDownItems.Add(none);
            }
        }

        private Image Swatch(int index)
        {
            Image image;
            if (swatches.TryGetValue(index, out image)) return image;
            image = Palette.MakeSwatch(index, P(16));
            swatches[index] = image;
            return image;
        }

        // ---------- data / layout ----------

        private static int GroupOf(Note n, DateTime now)
        {
            DateTime? start = Fmt.Parse(n.Start);
            DateTime? due = Fmt.Parse(n.Due);
            if (start.HasValue && now < start.Value) return 3;
            if (due.HasValue) return now > due.Value ? 0 : 1;
            return 2;
        }

        private List<Note> BuildView(DateTime now)
        {
            return section.Notes
                .OrderBy(n => GroupOf(n, now))
                .ThenBy(n =>
                {
                    DateTime? d = Fmt.Parse(n.Due);
                    return d.HasValue ? d.Value : DateTime.MaxValue;
                })
                .ThenByDescending(n =>
                {
                    DateTime? c = Fmt.Parse(n.Created);
                    return c.HasValue ? c.Value : DateTime.MinValue;
                })
                .ToList();
        }

        private static double Urgency(DateTime? start, DateTime? due, DateTime now, bool notStarted, bool overdue)
        {
            if (notStarted) return 0.0;
            if (!due.HasValue) return 0.05;
            if (overdue) return 1.0;

            double p;
            if (start.HasValue && due.Value > start.Value)
            {
                double total = (due.Value - start.Value).TotalSeconds;
                double passed = (now - start.Value).TotalSeconds;
                p = total <= 0 ? 1.0 : passed / total;
            }
            else
            {
                double hours = (due.Value - now).TotalHours;
                p = 1.0 - Math.Log(1.0 + Math.Max(0.0, hours)) / Math.Log(1.0 + 168.0);
            }

            if (p < 0) p = 0;
            if (p > 1) p = 1;
            return p;
        }

        private void EnsureLayout()
        {
            if (!dirty) return;
            EnsureLayoutCore();
        }

        private void EnsureLayoutCore()
        {
            dirty = false;
            if (scroll < 0) scroll = 0;

            DateTime now = DateTime.Now;
            List<Note> view = BuildView(now);
            cards.Clear();

            float padX = F(14);
            float w = Width - padX * 2f;
            float y = headerH + F(10) - scroll;
            float total = F(10);
            float gap = F(9);
            int padTop = P(12);

            foreach (Note n in view)
            {
                DateTime? startAt = Fmt.Parse(n.Start);
                DateTime? dueAt = Fmt.Parse(n.Due);
                bool notStarted = startAt.HasValue && now < startAt.Value;
                bool overdue = dueAt.HasValue && now > dueAt.Value;
                double urgency = Urgency(startAt, dueAt, now, notStarted, overdue);

                string meta = "";
                Color metaColor = Palette.Muted;
                if (notStarted)
                {
                    meta = Fmt.Due(startAt.Value, now) + " 开始";
                    metaColor = Palette.Muted;
                }
                else if (dueAt.HasValue)
                {
                    double sec = (dueAt.Value - now).TotalSeconds;
                    if (sec <= 0)
                    {
                        meta = -sec < 60 ? "刚刚逾期" : "已逾期 " + Fmt.Span(-sec);
                    }
                    else if (sec < 60)
                    {
                        meta = "即将截止";
                    }
                    else
                    {
                        meta = Fmt.Due(dueAt.Value, now) + " · 还剩 " + Fmt.Span(sec);
                    }
                }

                Color bg;
                Color fg;
                Color border;
                if (notStarted)
                {
                    bg = Palette.IdleCard;
                    fg = Palette.IdleText;
                    border = Palette.IdleBorder;
                }
                else if (overdue)
                {
                    bg = Palette.Overdue;
                    fg = Palette.Cream;
                    border = Draw.Darken(Palette.Overdue, 0.18);
                    metaColor = Draw.Mix(Palette.Cream, bg, 0.16);
                }
                else if (!dueAt.HasValue)
                {
                    bg = Color.FromArgb(0xFF, 0xFD, 0xF7);
                    fg = Palette.Ink;
                    border = Palette.CardBorder;
                }
                else
                {
                    bg = Draw.Ramp(urgency);
                    fg = Draw.TextOn(bg);
                    border = Draw.Darken(bg, urgency > 0.6 ? 0.12 : 0.06);
                    metaColor = Draw.Mix(fg, bg, 0.18);
                }

                int textW = (int)Math.Max(F(40), w - F(42) - F(14));
                string raw = (n.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace('\n', ' ');
                string display = ClampText(raw, textW, 3);
                Size sz = TextRenderer.MeasureText(display, fCard, new Size(textW, 10000),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int lines = (int)Math.Round(sz.Height / (double)Math.Max(1, lineCard));
                if (lines < 1) lines = 1;
                if (lines > 3) lines = 3;
                int titleH = lines * lineCard;

                int metaH = meta.Length > 0 ? lineMeta : 0;
                float h = padTop + titleH + (metaH > 0 ? F(5) + metaH : 0) + F(13);
                if (h < F(56)) h = F(56);

                CardHit c = new CardHit();
                c.Note = n;
                c.Rect = new RectangleF(padX, y, w, h);
                c.Check = new RectangleF(padX + F(12), y + (h - F(20)) / 2f, F(20), F(20));
                c.TitleH = titleH;
                c.DisplayText = display;
                c.Meta = meta;
                c.MetaColor = metaColor;
                c.Bg = bg;
                c.Fg = fg;
                c.Border = border;
                c.NotStarted = notStarted;
                c.Overdue = overdue;

                cards.Add(c);
                y += h + gap;
                total += h + gap;
            }

            if (cards.Count > 0) total -= gap;
            totalContent = (int)Math.Ceiling(total + F(14));
            int viewH = ClientSize.Height - headerH;
            maxScroll = Math.Max(0, totalContent - viewH);

            if (scroll > maxScroll)
            {
                scroll = maxScroll;
                dirty = true;
                EnsureLayoutCore();
                return;
            }

            if (cards.Count == 0)
            {
                float bw = Math.Min(Width - F(56), F(256));
                float bh = F(132);
                float bx = (Width - bw) / 2f;
                float by = headerH + Math.Max(F(20), (ClientSize.Height - headerH - bh) / 2f - F(10));
                emptyRect = new RectangleF(bx, by, bw, bh);
            }
            else
            {
                emptyRect = RectangleF.Empty;
            }

            BuildScrollbar();
            toastRect = new RectangleF(F(12), ClientSize.Height - F(54), Width - F(24), F(42));
        }

        private string ClampText(string text, int width, int maxLines)
        {
            int maxH = maxLines * lineCard;
            Size whole = TextRenderer.MeasureText(text, fCard, new Size(width, 10000),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            if (whole.Height <= maxH) return text;

            int lo = 0;
            int hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                string t = text.Substring(0, mid).TrimEnd() + "…";
                Size sz = TextRenderer.MeasureText(t, fCard, new Size(width, 10000),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                if (sz.Height <= maxH) lo = mid + 1;
                else hi = mid;
            }

            int cut = Math.Max(0, lo - 1);
            return text.Substring(0, cut).TrimEnd() + "…";
        }

        private void BuildScrollbar()
        {
            int viewH = ClientSize.Height - headerH;
            if (maxScroll <= 0 || viewH < P(40))
            {
                scrollTrack = RectangleF.Empty;
                scrollThumb = RectangleF.Empty;
                return;
            }

            float x = Width - F(8);
            float top = headerH + F(8);
            float h = viewH - F(16);
            scrollTrack = new RectangleF(x, top, F(3.5f), h);
            float thumbH = Math.Max(F(34), h * (viewH / (float)Math.Max(1, totalContent)));
            float t = scroll / (float)maxScroll;
            float ty = top + (h - thumbH) * t;
            scrollThumb = new RectangleF(x - F(1), ty, F(5.5f), thumbH);
        }

        private void ScrollTo(int value)
        {
            if (value < 0) value = 0;
            if (value > maxScroll) value = maxScroll;
            if (value == scroll) return;
            scroll = value;
            dirty = true;
            Invalidate();
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            EnsureLayout();
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush b = new SolidBrush(WindowTint)) g.FillRectangle(b, ClientRectangle);

            DrawHeader(g);

            if (!compact)
            {
                Rectangle clip = new Rectangle(0, headerH, Width, Math.Max(0, Height - headerH));
                g.SetClip(clip);
                if (cards.Count == 0) DrawEmpty(g);
                else DrawCards(g);
                g.ResetClip();

                DrawScrollbar(g);
                DrawGrip(g);
                DrawToast(g);
            }

            DrawBorder(g);
        }

        private void GetTitleLayout(out RectangleF area, out RectangleF chevron, out RectangleF dot)
        {
            float titleX = P(34);
            float maxRight = HeaderRect(0).X - P(10);
            string name = string.IsNullOrEmpty(section.Name) ? "便签" : section.Name;
            Size ts = TextRenderer.MeasureText(name, fTitle, new Size(2000, 100),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            float chevX = titleX + ts.Width + P(6);
            float limit = maxRight - P(22);
            if (chevX > limit) chevX = limit;
            if (chevX < titleX + P(12)) chevX = titleX + P(12);

            area = new RectangleF(titleX - P(3), P(5), Math.Max(P(24), chevX - titleX - P(4)), P(30));
            chevron = new RectangleF(chevX, P(10), P(22), P(22));
            dot = new RectangleF(P(18), P(16), P(10), P(10));
        }

        private void DrawHeader(Graphics g)
        {
            GetTitleLayout(out titleRect, out sectionMenuRect, out sectionDotRect);

            if (titleEditing)
            {
                using (GraphicsPath path = Draw.Round(titleRect, F(7)))
                using (Pen pen = new Pen(AccentColor, F(1.4f)))
                {
                    g.DrawPath(pen, path);
                }
            }
            else
            {
                if (hoverTitle)
                {
                    using (GraphicsPath path = Draw.Round(titleRect, F(7)))
                    using (SolidBrush b = new SolidBrush(Draw.Mix(WindowTint, AccentColor, 0.12)))
                    {
                        g.FillPath(b, path);
                    }
                }

                TextRenderer.DrawText(
                    g,
                    string.IsNullOrEmpty(section.Name) ? "便签" : section.Name,
                    fTitle,
                    Rectangle.Round(titleRect),
                    Palette.Ink,
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping);
            }

            using (SolidBrush b = new SolidBrush(AccentColor))
            {
                g.FillEllipse(b, sectionDotRect);
            }
            using (Pen ring = new Pen(Draw.Mix(AccentColor, Palette.Ink, 0.2), F(1f)))
            {
                g.DrawEllipse(ring, sectionDotRect);
            }
            if (hoverSectionDot)
            {
                using (Pen halo = new Pen(Draw.Mix(AccentColor, WindowTint, 0.5), F(1.8f)))
                {
                    g.DrawEllipse(halo, sectionDotRect.X - F(3), sectionDotRect.Y - F(3),
                        sectionDotRect.Width + F(6), sectionDotRect.Height + F(6));
                }
            }

            if (hoverSectionMenu)
            {
                using (SolidBrush b = new SolidBrush(Draw.Mix(WindowTint, AccentColor, 0.12)))
                {
                    g.FillEllipse(b, sectionMenuRect);
                }
            }
            float cx = sectionMenuRect.X + sectionMenuRect.Width / 2f;
            float cy = sectionMenuRect.Y + sectionMenuRect.Height / 2f;
            using (Pen pen = new Pen(hoverSectionMenu ? AccentColor : Palette.Muted, F(1.7f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - F(3.6f), cy - F(1.6f), cx, cy + F(2.4f));
                g.DrawLine(pen, cx + F(3.6f), cy - F(1.6f), cx, cy + F(2.4f));
            }

            string sub;
            if (hoverTitle) sub = "点击修改标题";
            else if (hoverSectionMenu || hoverSectionDot) sub = "分区菜单：新建 / 打开 / 换色";
            else if (hoverHeader >= 0) sub = HeaderTip(hoverHeader);
            else sub = SubtitleText();

            TextRenderer.DrawText(
                g,
                sub,
                fSub,
                new Rectangle(P(18), P(34), Width - P(150), P(18)),
                Palette.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            for (int i = 0; i < 4; i++) DrawHeaderButton(g, i);
        }

        private string SubtitleText()
        {
            DateTime now = DateTime.Now;
            int total = section.Notes.Count;
            int overdue = 0;
            foreach (Note n in section.Notes)
            {
                DateTime? due = Fmt.Parse(n.Due);
                if (due.HasValue && now > due.Value) overdue++;
            }

            string t = "Nootes";
            if (total == 0) t += " · 暂无便签";
            else t += " · " + total + " 条待办";
            if (overdue > 0) t += " · " + overdue + " 条逾期";
            return t;
        }

        private string HeaderTip(int index)
        {
            switch (index)
            {
                case 0: return "新建便签";
                case 1: return TopMost ? "取消置顶" : "窗口置顶";
                case 2: return "最小化到任务栏";
                default: return "关闭此窗口（自动保存）";
            }
        }

        private RectangleF HeaderRect(int index)
        {
            float bs = F(28);
            float gap = F(3);
            float right = Width - F(10);
            float top = (headerH - bs) / 2f;
            float x = right - bs - (3 - index) * (bs + gap);
            return new RectangleF(x, top, bs, bs);
        }

        private void DrawHeaderButton(Graphics g, int index)
        {
            RectangleF r = HeaderRect(index);
            bool hover = hoverHeader == index;
            bool pressed = pressedHeader == index;
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;

            if (index == 0)
            {
                Color fill = pressed
                    ? Draw.Darken(AccentColor, 0.12)
                    : (hover ? Draw.Mix(AccentColor, Color.White, 0.1) : AccentColor);
                using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, r);
                using (Pen pen = new Pen(Palette.Cream, F(1.9f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx - F(4.5f), cy, cx + F(4.5f), cy);
                    g.DrawLine(pen, cx, cy - F(4.5f), cx, cy + F(4.5f));
                }
                return;
            }

            if (hover)
            {
                Color bg = index == 3
                    ? Color.FromArgb(0xF3, 0xDE, 0xD3)
                    : Draw.Mix(WindowTint, AccentColor, 0.12);
                using (SolidBrush b = new SolidBrush(bg)) g.FillEllipse(b, r);
            }

            if (index == 1)
            {
                Color c = TopMost ? AccentColor : Palette.Muted;
                using (Pen pen = new Pen(c, F(1.75f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLine(pen, cx, cy + F(6.5f), cx, cy - F(5.5f));
                    g.DrawLine(pen, cx - F(3.8f), cy - F(1.8f), cx, cy - F(5.6f));
                    g.DrawLine(pen, cx + F(3.8f), cy - F(1.8f), cx, cy - F(5.6f));
                    g.DrawLine(pen, cx - F(4.6f), cy + F(6.5f), cx + F(4.6f), cy + F(6.5f));
                }
                return;
            }

            Color ink = index == 3 && hover ? Palette.Danger : Palette.Ink;
            using (Pen pen = new Pen(ink, F(1.7f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (index == 2)
                {
                    g.DrawLine(pen, cx - F(4.6f), cy, cx + F(4.6f), cy);
                }
                else
                {
                    g.DrawLine(pen, cx - F(4.2f), cy - F(4.2f), cx + F(4.2f), cy + F(4.2f));
                    g.DrawLine(pen, cx + F(4.2f), cy - F(4.2f), cx - F(4.2f), cy + F(4.2f));
                }
            }
        }

        private void DrawCards(Graphics g)
        {
            foreach (CardHit c in cards)
            {
                if (c.Rect.Bottom < headerH || c.Rect.Top > Height) continue;
                DrawCard(g, c, hoverCardId == c.Note.Id);
            }
        }

        private void DrawCard(Graphics g, CardHit c, bool hover)
        {
            RectangleF r = c.Rect;
            double anim = 0;
            DateTime started;
            if (animating.TryGetValue(c.Note.Id, out started))
            {
                anim = (DateTime.UtcNow - started).TotalMilliseconds / 165.0;
                if (anim < 0) anim = 0;
                if (anim > 1) anim = 1;
            }

            Color bg = c.Bg;
            Color fg = c.Fg;
            Color border = c.Border;
            if (anim > 0)
            {
                bg = Draw.Mix(bg, WindowTint, anim);
                fg = Draw.Mix(fg, WindowTint, anim);
                border = Draw.Mix(border, WindowTint, anim);
            }

            using (GraphicsPath path = Draw.Round(r, F(11)))
            {
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, path);
                using (Pen pen = new Pen(border, hover ? F(1.6f) : F(1f)))
                {
                    if (c.NotStarted)
                    {
                        pen.DashStyle = DashStyle.Dash;
                        pen.DashPattern = new float[] { 4f, 4f };
                    }
                    g.DrawPath(pen, path);
                }
            }

            RectangleF cb = c.Check;
            using (SolidBrush fill = new SolidBrush(Draw.Mix(bg, fg, hover && hoverCheckOn ? 0.16 : 0.05)))
            {
                g.FillEllipse(fill, cb);
            }
            using (Pen ring = new Pen(Draw.Mix(fg, bg, 0.3), F(1.5f)))
            {
                g.DrawEllipse(ring, cb);
            }
            if (hover)
            {
                using (Pen check = new Pen(hoverCheckOn ? fg : Draw.Mix(fg, bg, 0.52), F(1.7f)))
                {
                    check.StartCap = LineCap.Round;
                    check.EndCap = LineCap.Round;
                    float x = cb.X;
                    float y = cb.Y;
                    float d = cb.Width;
                    g.DrawLines(check, new PointF[]
                    {
                        new PointF(x + d * 0.27f, y + d * 0.52f),
                        new PointF(x + d * 0.44f, y + d * 0.69f),
                        new PointF(x + d * 0.74f, y + d * 0.33f)
                    });
                }
            }

            float tx = c.Rect.X + F(42);
            float tw = c.Rect.Width - F(42) - F(14);
            Rectangle titleRect = new Rectangle((int)tx, (int)(c.Rect.Y + F(12)), (int)tw, c.TitleH);
            TextRenderer.DrawText(
                g,
                c.DisplayText,
                fCard,
                titleRect,
                fg,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                TextFormatFlags.PreserveGraphicsClipping);

            if (c.Meta.Length > 0)
            {
                int my = (int)(c.Rect.Y + F(12) + c.TitleH + F(5));
                Rectangle metaRect = new Rectangle((int)tx, my, (int)tw, lineMeta + 2);
                TextRenderer.DrawText(
                    g,
                    c.Meta,
                    c.Overdue ? fMetaBold : fMeta,
                    metaRect,
                    c.MetaColor,
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping);
            }
        }

        private void DrawEmpty(Graphics g)
        {
            RectangleF r = emptyRect;
            if (r.Width <= 0) return;

            using (GraphicsPath path = Draw.Round(r, F(14)))
            {
                using (SolidBrush b = new SolidBrush(Draw.Mix(WindowTint, Color.White, 0.55))) g.FillPath(b, path);
                using (Pen pen = new Pen(hoverEmpty ? AccentColor : Palette.IdleBorder, F(1.4f)))
                {
                    pen.DashStyle = DashStyle.Dash;
                    pen.DashPattern = new float[] { 5f, 4f };
                    g.DrawPath(pen, path);
                }
            }

            float cx = r.X + r.Width / 2f;
            float cy = r.Y + F(38);
            using (SolidBrush b = new SolidBrush(hoverEmpty ? AccentColor : Draw.Mix(AccentColor, WindowTint, 0.25)))
            {
                g.FillEllipse(b, cx - F(14), cy - F(14), F(28), F(28));
            }
            using (Pen pen = new Pen(Palette.Cream, F(1.9f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - F(5), cy, cx + F(5), cy);
                g.DrawLine(pen, cx, cy - F(5), cx, cy + F(5));
            }

            TextRenderer.DrawText(
                g,
                "这个分区还没有便签",
                fEmpty,
                new Rectangle((int)r.X, (int)(r.Y + F(64)), (int)r.Width, P(24)),
                Palette.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(
                g,
                "点击这里新建 · 点标题可改名",
                fEmptySmall,
                new Rectangle((int)r.X, (int)(r.Y + F(92)), (int)r.Width, P(20)),
                Palette.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        private void DrawScrollbar(Graphics g)
        {
            if (scrollThumb.Height <= 0) return;

            using (SolidBrush b = new SolidBrush(Color.FromArgb(0xE9, 0xDF, 0xCD)))
            {
                g.FillRectangle(b, scrollTrack);
            }
            Color thumb = thumbDragging
                ? Draw.Mix(Palette.Muted, Palette.Window, 0.15)
                : Color.FromArgb(0xC9, 0xBB, 0xA2);
            using (GraphicsPath p = Draw.Round(scrollThumb, scrollThumb.Width / 2f))
            using (SolidBrush b = new SolidBrush(thumb))
            {
                g.FillPath(b, p);
            }
        }

        private void DrawToast(Graphics g)
        {
            if (!toastVisible) return;

            RectangleF r = toastRect;
            try
            {
            using (GraphicsPath path = Draw.Round(new RectangleF(r.X, r.Y + F(2), r.Width, r.Height), F(11)))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(30, 0, 0, 0)))
            {
                g.FillPath(shadow, path);
            }
            using (GraphicsPath path = Draw.Round(r, F(11)))
            {
                using (SolidBrush b = new SolidBrush(Palette.Dark)) g.FillPath(b, path);
                TextRenderer.DrawText(
                    g,
                    toastMessage,
                    fToast,
                    new Rectangle((int)(r.X + F(16)), (int)r.Y, (int)(r.Width - F(76)), (int)r.Height),
                    Palette.Cream,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                TextRenderer.DrawText(
                    g,
                    "撤销",
                    fToast,
                    new Rectangle((int)(r.Right - F(60)), (int)r.Y, (int)(F(48)), (int)r.Height),
                    Color.FromArgb(0xF0, 0xB1, 0x8C),
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter);
            }
            }
            catch
            {
            }
        }

        private void DrawGrip(Graphics g)
        {
            using (Pen pen = new Pen(Draw.Mix(Palette.WindowBorder, AccentColor, 0.3), F(1.3f)))
            {
                for (int i = 0; i < 3; i++)
                {
                    g.DrawLine(pen, Width - F(8 + i * 4), Height - F(3), Width - F(3), Height - F(8 + i * 4));
                }
            }
        }

        private void DrawBorder(Graphics g)
        {
            using (Pen pen = new Pen(BorderTint, F(1.1f)))
            {
                g.DrawRectangle(pen, 0.5f, 0.5f, Width - 1f, Height - 1f);
            }
        }

        // ---------- title / sections ----------

        public void BeginTitleEdit()
        {
            CommitTitleEdit();

            RectangleF area;
            RectangleF chevron;
            RectangleF dot;
            GetTitleLayout(out area, out chevron, out dot);

            if (titleEdit == null)
            {
                titleEdit = new TextBox();
                titleEdit.BorderStyle = BorderStyle.None;
                titleEdit.Font = fTitle;
                titleEdit.ForeColor = Palette.Ink;
                titleEdit.MaxLength = 24;
                titleEdit.KeyDown += TitleEditKeyDown;
                titleEdit.LostFocus += delegate { CommitTitleEdit(); };
                Controls.Add(titleEdit);
            }

            titleEditing = true;
            titleEdit.Text = section.Name;
            titleEdit.BackColor = Draw.Mix(WindowTint, Color.White, 0.72);

            int boxW = Math.Max(P(40), (int)area.Width - P(6));
            int boxH = Math.Max(P(22), titleEdit.Height);
            int boxX = (int)area.X + P(3);
            int boxY = (int)area.Y + (int)((area.Height - boxH) / 2f);
            titleEdit.SetBounds(boxX, boxY, boxW, boxH);
            titleEdit.Visible = true;
            titleEdit.BringToFront();
            Activate();
            titleEdit.Focus();
            titleEdit.SelectAll();
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed || titleEdit == null || !titleEdit.Visible) return;
                if (!titleEditing) return;
                titleEdit.Focus();
                titleEdit.SelectAll();
            }));
            Invalidate();
        }

        private void TitleEditKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CommitTitleEdit();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CancelTitleEdit();
            }
        }

        private void CommitTitleEdit()
        {
            if (!titleEditing) return;
            titleEditing = false;

            string name = (titleEdit.Text ?? "").Trim();
            if (name.Length == 0) name = section.Name;
            if (name.Length > 24) name = name.Substring(0, 24);
            titleEdit.Visible = false;

            if (name != section.Name)
            {
                section.Name = name;
                UpdateCaption();
                app.Save();
            }

            if (!IsDisposed) Focus();
            Invalidate();
        }

        private void CancelTitleEdit()
        {
            if (!titleEditing) return;
            titleEditing = false;
            if (titleEdit != null) titleEdit.Visible = false;
            if (!IsDisposed) Focus();
            Invalidate();
        }

        private void ShowSectionMenu()
        {
            CommitTitleEdit();

            RectangleF area;
            RectangleF chevron;
            RectangleF dot;
            GetTitleLayout(out area, out chevron, out dot);

            if (sectionMenu != null)
            {
                sectionMenu.Dispose();
                sectionMenu = null;
            }

            ContextMenuStrip m = new ContextMenuStrip();
            m.Font = fMenu;
            m.ImageScalingSize = new Size(P(16), P(16));
            m.ShowImageMargin = true;
            m.ShowCheckMargin = false;

            foreach (Section s in app.Store.Sections)
            {
                Section target = s;
                string label = (s.Id == section.Id ? "✓ " : "") + s.Name;
                if (s.Notes.Count > 0) label += "  (" + s.Notes.Count + ")";
                ToolStripMenuItem item = new ToolStripMenuItem(label, Swatch(s.ColorIndex));
                item.Click += delegate { app.OpenSection(target, false, true); };
                m.Items.Add(item);
            }

            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem add = new ToolStripMenuItem("新建分区");
            add.Click += delegate { app.NewSection(this); };
            m.Items.Add(add);

            ToolStripMenuItem rename = new ToolStripMenuItem("重命名标题");
            rename.Click += delegate { BeginTitleEdit(); };
            m.Items.Add(rename);

            ToolStripMenuItem colors = new ToolStripMenuItem("分区颜色");
            for (int i = 0; i < Palette.SectionColors.Length; i++)
            {
                int index = i;
                string label = (i == section.ColorIndex ? "✓ " : "") + Palette.SectionNames[i];
                ToolStripMenuItem colorItem = new ToolStripMenuItem(label, Swatch(i));
                colorItem.Click += delegate { SetSectionColor(index); };
                colors.DropDownItems.Add(colorItem);
            }
            m.Items.Add(colors);

            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem close = new ToolStripMenuItem("关闭此窗口");
            close.Click += delegate { Close(); };
            m.Items.Add(close);

            ToolStripMenuItem exit = new ToolStripMenuItem("退出 Nootes");
            exit.Click += delegate { app.ExitAll(); };
            m.Items.Add(exit);

            sectionMenu = m;
            m.Show(this, new Point((int)chevron.X, headerH + P(2)));
        }

        private void SetSectionColor(int index)
        {
            if (index < 0 || index >= Palette.SectionColors.Length) return;
            if (index == section.ColorIndex) return;
            section.ColorIndex = index;
            app.Save();
            Invalidate();
        }

        private bool HitTitle(Point p)
        {
            if (titleEditing) return false;
            RectangleF area;
            RectangleF chevron;
            RectangleF dot;
            GetTitleLayout(out area, out chevron, out dot);
            return area.Contains(p);
        }

        private bool HitSectionMenuButton(Point p)
        {
            RectangleF area;
            RectangleF chevron;
            RectangleF dot;
            GetTitleLayout(out area, out chevron, out dot);
            RectangleF hit = new RectangleF(chevron.X - P(2), chevron.Y - P(2), chevron.Width + P(4), chevron.Height + P(4));
            return hit.Contains(p);
        }

        private bool HitSectionDot(Point p)
        {
            RectangleF area;
            RectangleF chevron;
            RectangleF dot;
            GetTitleLayout(out area, out chevron, out dot);
            RectangleF hit = new RectangleF(dot.X - P(4), dot.Y - P(4), dot.Width + P(8), dot.Height + P(8));
            return hit.Contains(p);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopTimers();

                if (sectionMenu != null)
                {
                    sectionMenu.Dispose();
                    sectionMenu = null;
                }
                if (menu != null)
                {
                    menu.Dispose();
                    menu = null;
                }
                foreach (Image image in swatches.Values)
                {
                    image.Dispose();
                }
                swatches.Clear();
            }
            base.Dispose(disposing);

            if (disposing)
            {
                DisposeFont(fTitle);
                DisposeFont(fSub);
                DisposeFont(fCard);
                DisposeFont(fMeta);
                DisposeFont(fMetaBold);
                DisposeFont(fToast);
                DisposeFont(fEmpty);
                DisposeFont(fEmptySmall);
                DisposeFont(fMenu);
                if (windowIcon != null)
                {
                    windowIcon.Dispose();
                    windowIcon = null;
                }
            }
        }

        private static void DisposeFont(Font font)
        {
            if (font != null) font.Dispose();
        }

        private void StopTimers()
        {
            if (timersStopped) return;
            timersStopped = true;
            clockTimer.Stop();
            clockTimer.Dispose();
            toastTimer.Stop();
            toastTimer.Dispose();
            animTimer.Stop();
            animTimer.Dispose();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            StopTimers();
            base.OnFormClosed(e);
        }

        // ---------- interaction ----------

        private int HitHeader(Point p)
        {
            if (p.Y > headerH) return -1;
            for (int i = 0; i < 4; i++)
            {
                if (HeaderRect(i).Contains(p)) return i;
            }
            return -1;
        }

        private CardHit HitCard(Point p)
        {
            if (p.Y < headerH) return null;
            for (int i = cards.Count - 1; i >= 0; i--)
            {
                CardHit c = cards[i];
                if (c.Rect.Contains(p.X, p.Y)) return c;
            }
            return null;
        }

        private CardHit FindCard(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].Note.Id == id) return cards[i];
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = e.Location;

            if (dragging)
            {
                Point now = Cursor.Position;
                int dx = now.X - dragScreenStart.X;
                int dy = now.Y - dragScreenStart.Y;
                if (Math.Abs(dx) > 2 || Math.Abs(dy) > 2) dragMoved = true;
                Location = new Point(dragFormStart.X + dx, dragFormStart.Y + dy);
                return;
            }

            if (thumbDragging)
            {
                float top = scrollTrack.Y;
                float h = scrollTrack.Height;
                float thumbH = scrollThumb.Height;
                float ratio = (p.Y - thumbDragOffset - top) / Math.Max(1f, h - thumbH);
                if (ratio < 0) ratio = 0;
                if (ratio > 1) ratio = 1;
                ScrollTo((int)Math.Round(ratio * maxScroll));
                return;
            }

            EnsureLayout();

            int newHeader = HitHeader(p);
            CardHit ch = HitCard(p);
            string newCardId = ch != null ? ch.Note.Id : null;
            bool newCheck = ch != null && ch.Check.Contains(p.X, p.Y);
            bool newEmpty = cards.Count == 0 && emptyRect.Contains(p);
            bool newToast = toastVisible && toastRect.Contains(p);
            bool newHoverTitle = HitTitle(p);
            bool newHoverMenu = HitSectionMenuButton(p);
            bool newHoverDot = HitSectionDot(p);

            if (newHeader != hoverHeader || newCardId != hoverCardId || newCheck != hoverCheckOn ||
                newEmpty != hoverEmpty || newHoverTitle != hoverTitle ||
                newHoverMenu != hoverSectionMenu || newHoverDot != hoverSectionDot)
            {
                hoverHeader = newHeader;
                hoverCardId = newCardId;
                hoverCheckOn = newCheck;
                hoverEmpty = newEmpty;
                hoverTitle = newHoverTitle;
                hoverSectionMenu = newHoverMenu;
                hoverSectionDot = newHoverDot;
                Invalidate();
            }

            if (newHoverTitle) Cursor = Cursors.IBeam;
            else if (newHoverMenu || newHoverDot || newHeader >= 0 || newCardId != null || newEmpty || newToast)
                Cursor = Cursors.Hand;
            else if (p.Y <= headerH) Cursor = Cursors.SizeAll;
            else Cursor = Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverHeader != -1 || hoverCardId != null || hoverEmpty || hoverCheckOn ||
                hoverTitle || hoverSectionMenu || hoverSectionDot)
            {
                hoverHeader = -1;
                hoverCardId = null;
                hoverCheckOn = false;
                hoverEmpty = false;
                hoverTitle = false;
                hoverSectionMenu = false;
                hoverSectionDot = false;
                pressedTitle = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Right)
            {
                EnsureLayout();
                if (e.Y <= headerH)
                {
                    ShowSectionMenu();
                    return;
                }
                CardHit c = HitCard(e.Location);
                if (c != null)
                {
                    menuNote = c.Note;
                    menu.Show(this, e.Location);
                }
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            Point p = e.Location;
            EnsureLayout();
            pressedTitle = false;

            if (HitTitle(p))
            {
                pressedTitle = true;
                return;
            }
            if (HitSectionMenuButton(p) || HitSectionDot(p))
            {
                ShowSectionMenu();
                return;
            }

            if (compact)
            {
                int compactButton = HitHeader(p);
                if (compactButton >= 0)
                {
                    pressedHeader = compactButton;
                    Invalidate();
                }
                else if (p.Y <= headerH)
                {
                    StartDrag();
                }
                return;
            }

            if (toastVisible && toastRect.Contains(p))
            {
                UndoLast();
                return;
            }

            if (scrollThumb.Height > 0 && scrollThumb.Contains(p))
            {
                thumbDragging = true;
                thumbDragOffset = p.Y - (int)scrollThumb.Y;
                Capture = true;
                Invalidate();
                return;
            }

            if (scrollTrack.Height > 0 && scrollTrack.Contains(p))
            {
                int viewH = ClientSize.Height - headerH;
                ScrollTo(scroll + (p.Y < scrollThumb.Y ? -viewH : viewH));
                return;
            }

            int hb = HitHeader(p);
            if (hb >= 0)
            {
                pressedHeader = hb;
                Invalidate();
                return;
            }

            if (p.Y <= headerH)
            {
                StartDrag();
                return;
            }

            if (cards.Count == 0 && emptyRect.Contains(p))
            {
                pressedEmpty = true;
                return;
            }

            CardHit card = HitCard(p);
            if (card != null)
            {
                if (card.Check.Contains(p.X, p.Y)) pressedCheckId = card.Note.Id;
                else pressedCardId = card.Note.Id;
            }
        }

        private void StartDrag()
        {
            dragging = true;
            dragMoved = false;
            dragScreenStart = Cursor.Position;
            dragFormStart = Location;
            Capture = true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            Point p = e.Location;

            if (pressedTitle)
            {
                pressedTitle = false;
                if (HitTitle(p)) BeginTitleEdit();
                return;
            }

            if (dragging)
            {
                dragging = false;
                Capture = false;
                if (dragMoved) app.Save();
                return;
            }

            if (thumbDragging)
            {
                thumbDragging = false;
                Capture = false;
                Invalidate();
                return;
            }

            if (pressedHeader >= 0)
            {
                int hb = pressedHeader;
                pressedHeader = -1;
                if (HitHeader(p) == hb) HeaderAction(hb);
                Invalidate();
                return;
            }

            if (pressedCheckId != null)
            {
                string id = pressedCheckId;
                pressedCheckId = null;
                CardHit c = HitCard(p);
                if (c != null && c.Note.Id == id && c.Check.Contains(p.X, p.Y)) CompleteNote(c.Note);
                else Invalidate();
                return;
            }

            if (pressedCardId != null)
            {
                string id = pressedCardId;
                pressedCardId = null;
                CardHit c = HitCard(p);
                if (c != null && c.Note.Id == id) EditNote(c.Note);
                return;
            }

            if (pressedEmpty)
            {
                pressedEmpty = false;
                if (emptyRect.Contains(p)) NewNote();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.Y > headerH) return;
            if (HitHeader(e.Location) >= 0) return;
            if (HitTitle(e.Location) || HitSectionMenuButton(e.Location) || HitSectionDot(e.Location)) return;
            if (dragging)
            {
                dragging = false;
                Capture = false;
            }
            ToggleCompact();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (compact) return;
            EnsureLayout();
            if (maxScroll <= 0) return;
            int steps = e.Delta / 120;
            if (steps == 0) steps = e.Delta > 0 ? 1 : -1;
            ScrollTo(scroll - steps * P(56));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (titleEditing) return base.ProcessCmdKey(ref msg, keyData);

            if (keyData == (Keys.Control | Keys.N))
            {
                NewNote();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.N))
            {
                app.NewSection(this);
                return true;
            }
            if (keyData == (Keys.Control | Keys.M))
            {
                ToggleCompact();
                return true;
            }
            if (keyData == (Keys.Control | Keys.W))
            {
                Close();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Q))
            {
                app.ExitAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void HeaderAction(int index)
        {
            switch (index)
            {
                case 0:
                    NewNote();
                    break;
                case 1:
                    ToggleTopMost();
                    break;
                case 2:
                    WindowState = FormWindowState.Minimized;
                    break;
                case 3:
                    Close();
                    break;
            }
        }

        private void ToggleTopMost()
        {
            TopMost = !TopMost;
            section.TopMost = TopMost;
            app.Save();
            Invalidate();
        }

        private void ToggleCompact()
        {
            suppressResize = true;
            if (!compact)
            {
                expandedHeight = Height;
                compact = true;
                MinimumSize = new Size(P(250), headerH);
                Height = headerH;
            }
            else
            {
                compact = false;
                MinimumSize = new Size(P(270), P(220));
                Height = expandedHeight;
            }
            suppressResize = false;
            dirty = true;
            app.Save();
            Invalidate();
        }

        private void NewNote()
        {
            using (EditorForm editor = new EditorForm(null))
            {
                editor.TopMost = TopMost;
                PositionEditor(editor);
                if (editor.ShowDialog(this) != DialogResult.OK || editor.Result == null) return;

                section.Notes.Add(editor.Result);
                app.Save();
                dirty = true;
                EnsureLayout();
                ScrollToShow(editor.Result);
                Invalidate();
            }
        }

        private void EditNote(Note note)
        {
            using (EditorForm editor = new EditorForm(note))
            {
                editor.TopMost = TopMost;
                PositionEditor(editor);
                if (editor.ShowDialog(this) != DialogResult.OK) return;

                if (editor.DeleteRequested)
                {
                    DeleteNote(note);
                    return;
                }

                if (editor.Result != null)
                {
                    int index = section.Notes.IndexOf(note);
                    if (index >= 0) section.Notes[index] = editor.Result;
                    app.Save();
                    dirty = true;
                    Invalidate();
                }
            }
        }

        private void PositionEditor(EditorForm editor)
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int x;
            int y;
            if (compact)
            {
                x = wa.Left + (wa.Width - editor.Width) / 2;
                y = wa.Top + (wa.Height - editor.Height) / 2;
            }
            else
            {
                x = Left + (Width - editor.Width) / 2;
                y = Top + (Height - editor.Height) / 2;
            }

            int margin = P(16);
            if (x < wa.Left + margin) x = wa.Left + margin;
            if (y < wa.Top + margin) y = wa.Top + margin;
            if (x + editor.Width > wa.Right - margin) x = wa.Right - editor.Width - margin;
            if (y + editor.Height > wa.Bottom - margin) y = wa.Bottom - editor.Height - margin;

            editor.StartPosition = FormStartPosition.Manual;
            editor.Location = new Point(x, y);
        }

        private void DeleteNote(Note note)
        {
            section.Notes.RemoveAll(delegate (Note n) { return n.Id == note.Id; });
            app.Save();
            dirty = true;
            SetToast("已删除", note);
            Invalidate();
        }

        private void CompleteNote(Note note)
        {
            if (!animating.ContainsKey(note.Id))
            {
                animating[note.Id] = DateTime.UtcNow;
                animTimer.Start();
                Invalidate();
            }
        }

        private void OnAnimTick()
        {
            List<string> finished = new List<string>();
            foreach (KeyValuePair<string, DateTime> kv in animating)
            {
                if ((DateTime.UtcNow - kv.Value).TotalMilliseconds >= 160) finished.Add(kv.Key);
            }

            if (finished.Count == 0)
            {
                Invalidate();
                return;
            }

            Note removed = null;
            foreach (string id in finished)
            {
                animating.Remove(id);
                Note n = section.Notes.FirstOrDefault(delegate (Note x) { return x.Id == id; });
                if (n != null)
                {
                    section.Notes.Remove(n);
                    removed = n;
                }
            }

            if (animating.Count == 0) animTimer.Stop();

            if (removed != null)
            {
                app.Save();
                dirty = true;
                SetToast("已完成", removed);
            }
            Invalidate();
        }

        private void SetToast(string message, Note note)
        {
            toastMessage = message;
            toastNote = note;
            toastVisible = true;
            toastTimer.Stop();
            toastTimer.Start();
        }

        private void UndoLast()
        {
            if (toastNote == null) return;
            bool exists = section.Notes.Any(delegate (Note n) { return n.Id == toastNote.Id; });
            if (!exists) section.Notes.Add(toastNote);
            app.Save();
            dirty = true;
            toastTimer.Stop();
            toastVisible = false;
            toastNote = null;
            Invalidate();
        }

        private void ScrollToShow(Note note)
        {
            CardHit hit = null;
            foreach (CardHit c in cards)
            {
                if (c.Note.Id == note.Id)
                {
                    hit = c;
                    break;
                }
            }
            if (hit == null) return;

            int viewTop = headerH + P(10);
            int viewBottom = ClientSize.Height - P(12);
            if (hit.Rect.Top >= viewTop && hit.Rect.Bottom <= viewBottom) return;

            int target = scroll + (int)(hit.Rect.Top - viewTop);
            if (hit.Rect.Height > viewBottom - viewTop) target = scroll + (int)(hit.Rect.Top - viewTop);
            ScrollTo(target);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!suppressResize && !compact && WindowState == FormWindowState.Normal && IsHandleCreated)
            {
                expandedHeight = Height;
            }
            dirty = true;
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (titleEditing) CommitTitleEdit();
            CaptureState();
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) // WM_NCHITTEST
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1 && !compact)
                {
                    Point p = PointToClient(Cursor.Position);
                    int edge = P(6);
                    int grip = P(16);
                    bool right = p.X >= ClientSize.Width - edge;
                    bool bottom = p.Y >= ClientSize.Height - edge;
                    bool corner = p.X >= ClientSize.Width - grip && p.Y >= ClientSize.Height - grip;
                    if (corner) m.Result = (IntPtr)17; // HTBOTTOMRIGHT
                    else if (right) m.Result = (IntPtr)11; // HTRIGHT
                    else if (bottom) m.Result = (IntPtr)15; // HTBOTTOM
                }
                return;
            }
            base.WndProc(ref m);
        }

        private class CardHit
        {
            public Note Note;
            public RectangleF Rect;
            public RectangleF Check;
            public int TitleH;
            public string DisplayText;
            public string Meta;
            public Color MetaColor;
            public Color Bg;
            public Color Fg;
            public Color Border;
            public bool NotStarted;
            public bool Overdue;
        }
    }
}
