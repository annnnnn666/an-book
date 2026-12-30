using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Keybox
{
    internal sealed class TrayMenu : ContextMenuStrip
    {
        private readonly ToolStripMenuItem toggleItem;
        private readonly ToolStripMenuItem exitItem;
        private readonly Font menuFont;
        private readonly ToolStripRenderer formalRenderer;
        private readonly ToolStripRenderer systemRenderer = new ToolStripSystemRenderer();

        internal TrayMenu(Func<bool> isWindowShown, Action toggle, Action exit)
        {
            menuFont = new Font(SystemFonts.MenuFont.FontFamily, 13, FontStyle.Regular, GraphicsUnit.Pixel);
            Font = menuFont;
            Padding = new Padding(5);
            MinimumSize = new Size(156, 0);
            ShowImageMargin = false;
            ShowCheckMargin = false;
            toggleItem = MakeItem("打开 " + Program.DisplayName, toggle);
            exitItem = MakeItem("退出 " + Program.DisplayName, exit);
            formalRenderer = new FormalRenderer(exitItem);
            Items.AddRange(new ToolStripItem[] { toggleItem, exitItem });
            Opening += (sender, args) =>
            {
                toggleItem.Text = isWindowShown() ? "隐藏窗口" : "打开 " + Program.DisplayName;
                ApplyAppearance();
            };
            ApplyAppearance();
        }

        private static ToolStripMenuItem MakeItem(string text, Action action)
        {
            var item = new ToolStripMenuItem(text) { AutoSize = false, Size = new Size(172, 36), Margin = new Padding(0, 1, 0, 1) };
            item.Click += (sender, args) => action();
            return item;
        }

        private void ApplyAppearance()
        {
            var highContrast = SystemInformation.HighContrast;
            BackColor = highContrast ? SystemColors.Menu : Color.White;
            Renderer = highContrast ? systemRenderer : formalRenderer;
            UpdateRegion();
        }

        protected override void OnSizeChanged(EventArgs args)
        {
            base.OnSizeChanged(args);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            var previous = Region;
            if (SystemInformation.HighContrast || Width < 20 || Height < 20)
                Region = null;
            else
                using (var outline = Rounded(new Rectangle(0, 0, Width, Height), 10)) Region = new Region(outline);
            if (previous != null) previous.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && menuFont != null) menuFont.Dispose();
        }

        private static GraphicsPath Rounded(Rectangle rectangle, int radius)
        {
            var corner = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(rectangle.Left, rectangle.Top, corner, corner, 180, 90);
            path.AddArc(rectangle.Right - corner, rectangle.Top, corner, corner, 270, 90);
            path.AddArc(rectangle.Right - corner, rectangle.Bottom - corner, corner, corner, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - corner, corner, corner, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class FormalRenderer : ToolStripRenderer
        {
            private static readonly Color Ink = Color.FromArgb(26, 32, 44);
            private static readonly Color Muted = Color.FromArgb(102, 112, 133);
            private static readonly Color Accent = Color.FromArgb(31, 79, 216);
            private static readonly Color Border = Color.FromArgb(227, 231, 239);
            private static readonly Color Highlight = Color.FromArgb(237, 242, 255);
            private readonly ToolStripItem exitItem;

            internal FormalRenderer(ToolStripItem exitItem) { this.exitItem = exitItem; }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs args)
            {
                args.Graphics.FillRectangle(Brushes.White, args.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs args)
            {
                var bounds = args.ToolStrip.ClientRectangle;
                if (bounds.Width < 20 || bounds.Height < 20) return;
                bounds.Width--;
                bounds.Height--;
                var state = args.Graphics.Save();
                args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var outline = Rounded(bounds, 10))
                using (var line = new Pen(Border)) args.Graphics.DrawPath(line, outline);
                args.Graphics.Restore(state);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs args)
            {
                var state = args.Graphics.Save();
                args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (args.Item.Selected)
                {
                    using (var outline = Rounded(new Rectangle(5, 1, args.Item.Width - 11, args.Item.Height - 3), 7))
                    using (var fill = new SolidBrush(Highlight)) args.Graphics.FillPath(fill, outline);
                }
                var iconTop = (args.Item.Height - 16) / 2;
                using (var line = new Pen(args.Item.Selected ? Accent : Muted, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    args.Graphics.TranslateTransform(14, iconTop);
                    if (args.Item == exitItem)
                    {
                        args.Graphics.DrawLines(line, new[] { new PointF(7, 2), new PointF(3, 2), new PointF(3, 14), new PointF(7, 14) });
                        args.Graphics.DrawLine(line, 6, 8, 14, 8);
                        args.Graphics.DrawLines(line, new[] { new PointF(11, 5), new PointF(14, 8), new PointF(11, 11) });
                    }
                    else
                    {
                        args.Graphics.DrawRectangle(line, 2, 3, 12, 10);
                        args.Graphics.DrawLine(line, 2, 6, 14, 6);
                    }
                }
                args.Graphics.Restore(state);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
            {
                var bounds = new Rectangle(38, 0, args.Item.Width - 48, args.Item.Height);
                var color = args.Item.Selected ? Accent : Ink;
                TextRenderer.DrawText(args.Graphics, args.Text, args.TextFont, bounds, color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
