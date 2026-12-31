using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.IO;
using MiniToolbox.Domain;

namespace MiniToolbox.Presentation
{
    internal sealed class ToolList : ListBox
    {
        public event Action<string, int> MoveRequested;
        private readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        public ToolList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 46; IntegralHeight = false;
            BorderStyle = BorderStyle.None; BackColor = Theme.Sidebar; ForeColor = Theme.Text; Font = Theme.Body;
            AccessibleName = "已有工具；Alt 加上下箭头调整顺序";
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var tool = (ToolRegistration)Items[e.Index]; bool selected = e.Index == SelectedIndex;
            using (var brush = new SolidBrush(selected ? Theme.Selected : Theme.Sidebar)) e.Graphics.FillRectangle(brush, e.Bounds);
            var iconRect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 11, 23, 24);
            Bitmap bitmap = ToolIcon(tool);
            if (bitmap != null) e.Graphics.DrawImage(bitmap, iconRect);
            else TextRenderer.DrawText(e.Graphics, tool.Enhanced ? "◇" : "▣", Theme.Brand, iconRect, Theme.Accent, TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(e.Graphics, tool.Name, Font, new Rectangle(e.Bounds.X + 40, e.Bounds.Y, e.Bounds.Width - 75, e.Bounds.Height), selected ? Theme.Text : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            int x = e.Bounds.Right - 20, y = e.Bounds.Y + 13;
            using (var pen = new Pen(e.Index == 0 ? Theme.Line : Theme.Muted, 1.3F)) e.Graphics.DrawLines(pen, new[] { new Point(x - 4, y + 2), new Point(x, y - 2), new Point(x + 4, y + 2) });
            y += 21;
            using (var pen = new Pen(e.Index == Items.Count - 1 ? Theme.Line : Theme.Muted, 1.3F)) e.Graphics.DrawLines(pen, new[] { new Point(x - 4, y - 2), new Point(x, y + 2), new Point(x + 4, y - 2) });
            if (Focused && selected) e.DrawFocusRectangle();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int index = IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Left && index >= 0 && e.X >= ClientSize.Width - 30)
            {
                int direction = e.Y - GetItemRectangle(index).Y < ItemHeight / 2 ? -1 : 1;
                if (MoveRequested != null) MoveRequested(((ToolRegistration)Items[index]).Id, direction);
                return;
            }
            base.OnMouseDown(e);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Alt && SelectedItem != null && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            { if (MoveRequested != null) MoveRequested(((ToolRegistration)SelectedItem).Id, e.KeyCode == Keys.Up ? -1 : 1); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
        private Bitmap ToolIcon(ToolRegistration tool)
        {
            string path = tool.Location;
            if (tool.Enhanced) path = Path.IsPathRooted(tool.Spec.Command) ? tool.Spec.Command : Path.Combine(path, tool.Spec.Command);
            Bitmap bitmap;
            if (icons.TryGetValue(path, out bitmap)) return bitmap;
            try
            {
                if (icons.Count >= 128) { foreach (var value in icons.Values) if (value != null) value.Dispose(); icons.Clear(); }
                using (var icon = Icon.ExtractAssociatedIcon(path)) using (var source = icon.ToBitmap()) bitmap = new Bitmap(source, 24, 24);
                icons[path] = bitmap; return bitmap;
            }
            catch { icons[path] = null; return null; }
        }
        protected override void Dispose(bool disposing)
        { if (disposing) { foreach (var bitmap in icons.Values) if (bitmap != null) bitmap.Dispose(); icons.Clear(); } base.Dispose(disposing); }
    }
}
