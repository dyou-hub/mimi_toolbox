using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiniToolbox.Presentation
{
    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(23, 24, 28), Sidebar = Color.FromArgb(27, 28, 33), Field = Color.FromArgb(30, 31, 38), Line = Color.FromArgb(46, 48, 58), Text = Color.FromArgb(220, 221, 230), Muted = Color.FromArgb(140, 145, 159), Accent = Color.FromArgb(168, 153, 217), Selected = Color.FromArgb(48, 43, 65);
        public static readonly Font Body = new Font("Microsoft YaHei UI", 9F), Small = new Font("Microsoft YaHei UI", 8F), Title = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold), Brand = new Font("Segoe UI", 12F, FontStyle.Bold);
        public static Button Button(string text, bool primary)
        {
            var b = new Button { Text = text, Height = 36, Width = 116, FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Field, ForeColor = primary ? Background : Text, Font = Body, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = primary ? Accent : Line; return b;
        }
        public static TextBox Input() { return new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Field, ForeColor = Text, Font = Body }; }
        public static Label Label(string text, Color color, int height) { return new Label { Text = text, ForeColor = color, AutoSize = false, Height = height, Font = Body }; }
        public static void Configure(Form form)
        {
            try { form.Icon = Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath); } catch { }
            form.Font = Body; form.BackColor = Background; form.ForeColor = Text; form.AutoScaleMode = AutoScaleMode.Dpi;
            form.StartPosition = FormStartPosition.CenterScreen;
        }
    }
}
