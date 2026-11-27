using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Nootes
{
    internal class EditorForm : Form
    {
        public Note Result;
        public bool DeleteRequested;

        private readonly Note original;
        private readonly float s;
        private readonly int W;
        private readonly int H;

        private Font fTitle;
        private Font fLabel;
        private Font fInput;
        private Font fChip;
        private Font fBtn;

        private TextBox box;
        private BoxCheck startCheck;
        private BoxCheck dueCheck;
        private DateTimePicker startPicker;
        private DateTimePicker duePicker;

        private string errorMessage = "";
        private int hoverBtn = -1;
        private int pressedBtn = -1;
        private int hoverChip = -1;
        private bool hoverClose;
        private bool dragging;
        private Point dragScreenStart;
        private Point dragFormStart;

        private RectangleF closeRect;
        private RectangleF saveRect;
        private RectangleF cancelRect;
        private RectangleF deleteRect;
        private readonly List<Chip> chips = new List<Chip>();

        public EditorForm(Note note)
        {
            original = note;
            s = Ui.Scale();

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = Palette.DialogBg;
            Text = note == null ? "新建便签" : "编辑便签";

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            W = P(392);
            H = P(448);
            ClientSize = new Size(W, H);

            MakeFonts();
            LayoutChrome();
            BuildControls(note);
            BuildChips();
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
            fTitle = new Font("Microsoft YaHei UI", F(15f), FontStyle.Bold, GraphicsUnit.Pixel);
            fLabel = new Font("Microsoft YaHei UI", F(12f), FontStyle.Regular, GraphicsUnit.Pixel);
            fInput = new Font("Microsoft YaHei UI", F(14f), FontStyle.Regular, GraphicsUnit.Pixel);
            fChip = new Font("Microsoft YaHei UI", F(11.5f), FontStyle.Regular, GraphicsUnit.Pixel);
            fBtn = new Font("Microsoft YaHei UI", F(13f), FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private void LayoutChrome()
        {
            closeRect = new RectangleF(W - P(40), P(12), P(28), P(28));
            saveRect = new RectangleF(W - P(24) - P(96), P(390), P(96), P(36));
            cancelRect = new RectangleF(saveRect.X - P(8) - P(88), P(390), P(88), P(36));
            deleteRect = new RectangleF(P(24), P(390), P(70), P(36));
        }

        private void BuildControls(Note note)
        {
            DateTime? start = note != null ? Fmt.Parse(note.Start) : null;
            DateTime? due = note != null ? Fmt.Parse(note.Due) : null;

            box = new TextBox();
            box.Multiline = true;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Palette.InputBg;
            box.ForeColor = Palette.Ink;
            box.Font = fInput;
            box.AcceptsReturn = true;
            box.ScrollBars = ScrollBars.Vertical;
            box.MaxLength = 2000;
            box.Text = note != null ? note.Text : "";
            box.SetBounds(P(32), P(86), W - P(64), P(120));
            box.TextChanged += delegate
            {
                if (errorMessage.Length > 0)
                {
                    errorMessage = "";
                    Invalidate();
                }
            };
            Controls.Add(box);

            startCheck = new BoxCheck();
            startCheck.S = s;
            startCheck.Font = fLabel;
            startCheck.ForeColor = Palette.Ink;
            startCheck.Text = "开始时间";
            startCheck.SetBounds(P(24), P(228), P(132), P(32));
            Controls.Add(startCheck);

            dueCheck = new BoxCheck();
            dueCheck.S = s;
            dueCheck.Font = fLabel;
            dueCheck.ForeColor = Palette.Ink;
            dueCheck.Text = "截止时间";
            dueCheck.SetBounds(P(24), P(266), P(132), P(32));
            Controls.Add(dueCheck);

            startPicker = new DateTimePicker();
            startPicker.Format = DateTimePickerFormat.Custom;
            startPicker.CustomFormat = "yyyy-MM-dd HH:mm";
            startPicker.Font = fLabel;
            startPicker.BackColor = Palette.InputBg;
            startPicker.ShowUpDown = false;
            startPicker.Value = start.HasValue ? start.Value : DateTime.Now;
            Controls.Add(startPicker);
            startPicker.SetBounds(P(162), P(228) + (P(32) - startPicker.Height) / 2, P(206), startPicker.Height);

            duePicker = new DateTimePicker();
            duePicker.Format = DateTimePickerFormat.Custom;
            duePicker.CustomFormat = "yyyy-MM-dd HH:mm";
            duePicker.Font = fLabel;
            duePicker.BackColor = Palette.InputBg;
            duePicker.ShowUpDown = false;
            duePicker.Value = due.HasValue ? due.Value : DefaultDue();
            Controls.Add(duePicker);
            duePicker.SetBounds(P(162), P(266) + (P(32) - duePicker.Height) / 2, P(206), duePicker.Height);

            startCheck.CheckedChanged += delegate
            {
                SyncPickers();
                errorMessage = "";
                Invalidate();
            };
            dueCheck.CheckedChanged += delegate
            {
                SyncPickers();
                errorMessage = "";
                Invalidate();
            };

            startCheck.Checked = start.HasValue;
            dueCheck.Checked = due.HasValue;
            SyncPickers();

            startPicker.ValueChanged += delegate { errorMessage = ""; };
            duePicker.ValueChanged += delegate { errorMessage = ""; };
        }

        private static DateTime DefaultDue()
        {
            DateTime t = DateTime.Now.AddHours(3);
            return new DateTime(t.Year, t.Month, t.Day, t.Hour, (t.Minute / 5) * 5, 0);
        }

        private void SyncPickers()
        {
            startPicker.Visible = startCheck.Checked;
            duePicker.Visible = dueCheck.Checked;
        }

        private void BuildChips()
        {
            chips.Clear();
            string[] labels = { "1 小时后", "明早 09:00", "3 天后", "1 周后" };
            float x = F(24);
            float y = F(306);
            float h = F(28);
            for (int i = 0; i < labels.Length; i++)
            {
                int tw = TextRenderer.MeasureText(labels[i], fChip, new Size(1000, 100),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                Chip chip = new Chip();
                chip.Kind = i;
                chip.Text = labels[i];
                chip.Rect = new RectangleF(x, y, tw + F(20), h);
                chips.Add(chip);
                x += tw + F(20) + F(7);
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.RoundCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Owner != null) TopMost = Owner.TopMost;
            box.Focus();
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Palette.DialogBg)) g.FillRectangle(b, ClientRectangle);

            TextRenderer.DrawText(g, Text, fTitle,
                new Rectangle(P(24), P(17), W - P(88), P(26)), Palette.Ink,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(g, "内容", fLabel,
                new Rectangle(P(24), P(56), P(200), P(18)), Palette.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            using (GraphicsPath path = Draw.Round(new RectangleF(P(24), P(76), W - P(48), P(136)), F(10)))
            {
                using (SolidBrush b = new SolidBrush(Palette.InputBg)) g.FillPath(b, path);
                using (Pen pen = new Pen(Palette.InputBorder, F(1.2f))) g.DrawPath(pen, path);
            }

            if (!startPicker.Visible)
            {
                TextRenderer.DrawText(g, "未设置", fLabel,
                    new Rectangle(P(162), P(235), P(150), P(18)), Palette.Faint,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            if (!duePicker.Visible)
            {
                TextRenderer.DrawText(g, "未设置", fLabel,
                    new Rectangle(P(162), P(273), P(150), P(18)), Palette.Faint,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }

            for (int i = 0; i < chips.Count; i++)
            {
                Chip chip = chips[i];
                bool hover = hoverChip == i;
                using (GraphicsPath path = Draw.Round(chip.Rect, F(14)))
                {
                    using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(0xE8, 0xDD, 0xC7) : Color.FromArgb(0xF4, 0xED, 0xDD)))
                    {
                        g.FillPath(b, path);
                    }
                }
                TextRenderer.DrawText(g, chip.Text, fChip,
                    Rectangle.Round(chip.Rect), Color.FromArgb(0x6E, 0x64, 0x53),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }

            if (errorMessage.Length > 0)
            {
                TextRenderer.DrawText(g, errorMessage, fLabel,
                    new Rectangle(P(24), P(344), W - P(48), P(18)), Palette.Danger,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            else
            {
                TextRenderer.DrawText(g, "Ctrl+Enter 保存 · Esc 取消", fLabel,
                    new Rectangle(P(24), P(344), W - P(48), P(18)), Palette.Faint,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }

            DrawClose(g);
            DrawButtons(g);
        }

        private void DrawClose(Graphics g)
        {
            if (hoverClose)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(0xF1, 0xE6, 0xDA))) g.FillEllipse(b, closeRect);
            }
            float cx = closeRect.X + closeRect.Width / 2f;
            float cy = closeRect.Y + closeRect.Height / 2f;
            using (Pen pen = new Pen(hoverClose ? Palette.Danger : Palette.Muted, F(1.6f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - F(4.2f), cy - F(4.2f), cx + F(4.2f), cy + F(4.2f));
                g.DrawLine(pen, cx + F(4.2f), cy - F(4.2f), cx - F(4.2f), cy + F(4.2f));
            }
        }

        private void DrawButtons(Graphics g)
        {
            using (GraphicsPath path = Draw.Round(saveRect, F(9)))
            {
                Color fill = hoverBtn == 2
                    ? Draw.Mix(Palette.Accent, Color.White, 0.08)
                    : Palette.Accent;
                if (pressedBtn == 2) fill = Draw.Darken(Palette.Accent, 0.08);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
            }
            TextRenderer.DrawText(g, "保存", fBtn, Rectangle.Round(saveRect), Palette.Cream,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            using (GraphicsPath path = Draw.Round(cancelRect, F(9)))
            {
                if (hoverBtn == 1)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(0xF2, 0xEB, 0xDB))) g.FillPath(b, path);
                }
                using (Pen pen = new Pen(Palette.InputBorder, F(1.2f))) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, "取消", fBtn, Rectangle.Round(cancelRect), Palette.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            if (original != null)
            {
                Color c = hoverBtn == 0 ? Draw.Darken(Palette.Danger, 0.15) : Palette.Danger;
                TextRenderer.DrawText(g, "删除", fLabel, Rectangle.Round(deleteRect), c,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        private int HitButton(Point p)
        {
            if (saveRect.Contains(p)) return 2;
            if (cancelRect.Contains(p)) return 1;
            if (original != null && deleteRect.Contains(p)) return 0;
            return -1;
        }

        private int HitChip(Point p)
        {
            for (int i = 0; i < chips.Count; i++)
            {
                if (chips[i].Rect.Contains(p)) return i;
            }
            return -1;
        }

        private void ApplyChip(int kind)
        {
            DateTime value;
            switch (kind)
            {
                case 0:
                    value = DateTime.Now.AddHours(1);
                    break;
                case 1:
                    value = DateTime.Today.AddDays(1).AddHours(9);
                    break;
                case 2:
                    value = DateTime.Now.AddDays(3);
                    break;
                default:
                    value = DateTime.Now.AddDays(7);
                    break;
            }

            dueCheck.Checked = true;
            duePicker.Value = value;
            duePicker.Visible = true;
            errorMessage = "";
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = e.Location;

            if (dragging)
            {
                Point now = Cursor.Position;
                Location = new Point(dragFormStart.X + now.X - dragScreenStart.X, dragFormStart.Y + now.Y - dragScreenStart.Y);
                return;
            }

            bool close = closeRect.Contains(p);
            int btn = HitButton(p);
            int chip = HitChip(p);

            if (close != hoverClose || btn != hoverBtn || chip != hoverChip)
            {
                hoverClose = close;
                hoverBtn = btn;
                hoverChip = chip;
                Invalidate();
            }

            Cursor = close || btn >= 0 || chip >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverClose = false;
            hoverBtn = -1;
            hoverChip = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Point p = e.Location;

            if (closeRect.Contains(p))
            {
                pressedBtn = 3;
                Invalidate();
                return;
            }

            int btn = HitButton(p);
            if (btn >= 0)
            {
                pressedBtn = btn;
                Invalidate();
                return;
            }

            int chip = HitChip(p);
            if (chip >= 0)
            {
                ApplyChip(chip);
                return;
            }

            if (e.Y < P(56))
            {
                dragging = true;
                dragScreenStart = Cursor.Position;
                dragFormStart = Location;
                Capture = true;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            if (dragging)
            {
                dragging = false;
                Capture = false;
                return;
            }

            int pressed = pressedBtn;
            pressedBtn = -1;
            if (pressed < 0) return;

            Point p = e.Location;
            if (pressed == 3)
            {
                if (closeRect.Contains(p)) CancelEdit();
                else Invalidate();
                return;
            }

            if (HitButton(p) != pressed)
            {
                Invalidate();
                return;
            }

            switch (pressed)
            {
                case 0:
                    DeleteRequested = true;
                    DialogResult = DialogResult.OK;
                    break;
                case 1:
                    CancelEdit();
                    break;
                case 2:
                    SaveEdit();
                    break;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CancelEdit();
            }
            else if (e.Control && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.S))
            {
                e.SuppressKeyPress = true;
                SaveEdit();
            }
        }

        private void CancelEdit()
        {
            DialogResult = DialogResult.Cancel;
        }

        private void SaveEdit()
        {
            string text = box.Text.Trim();
            if (text.Length == 0)
            {
                errorMessage = "内容不能为空";
                box.Focus();
                Invalidate();
                return;
            }

            DateTime? start = startCheck.Checked ? Normalize(startPicker.Value) : (DateTime?)null;
            DateTime? due = dueCheck.Checked ? Normalize(duePicker.Value) : (DateTime?)null;

            if (start.HasValue && due.HasValue && due.Value <= start.Value)
            {
                errorMessage = "截止时间需要晚于开始时间";
                Invalidate();
                return;
            }

            Note result = new Note();
            result.Id = original != null && !string.IsNullOrEmpty(original.Id)
                ? original.Id
                : Guid.NewGuid().ToString("N");
            result.Created = original != null && !string.IsNullOrEmpty(original.Created)
                ? original.Created
                : Fmt.Iso(DateTime.Now);
            result.Text = text;
            result.Start = start.HasValue ? Fmt.Iso(start.Value) : "";
            result.Due = due.HasValue ? Fmt.Iso(due.Value) : "";

            Result = result;
            DialogResult = DialogResult.OK;
        }

        private static DateTime Normalize(DateTime t)
        {
            return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
        }

        private class Chip
        {
            public int Kind;
            public string Text;
            public RectangleF Rect;
        }
    }

    internal class BoxCheck : CheckBox
    {        public float S = 1f;

        public BoxCheck()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Palette.DialogBg;
            AutoSize = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float box = 17f * S;
            float y = (Height - box) / 2f;
            RectangleF r = new RectangleF(1f, y, box, box);

            using (GraphicsPath path = Draw.Round(r, 4.5f * S))
            {
                Color fill = Checked ? Palette.Accent : Color.FromArgb(0xFF, 0xFD, 0xF8);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen pen = new Pen(Checked ? Palette.Accent : Color.FromArgb(0xCB, 0xBF, 0xA8), 1.3f * S))
                {
                    g.DrawPath(pen, path);
                }
            }

            if (Checked)
            {
                using (Pen pen = new Pen(Color.White, 2f * S))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(r.X + 4f * S, r.Y + 8.6f * S),
                        new PointF(r.X + 7f * S, r.Y + 12f * S),
                        new PointF(r.X + 13.2f * S, r.Y + 5f * S)
                    });
                }
            }

            Color fg = Enabled ? ForeColor : Palette.Faint;
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle((int)(box + 8f * S), 0, Width - (int)(box + 8f * S), Height),
                fg,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
