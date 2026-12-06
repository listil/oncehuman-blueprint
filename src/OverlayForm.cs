using System;
using System.Drawing;
using System.Windows.Forms;

namespace OnceHumanBlueprint
{
    /// <summary>게임 위에 뜨는 결과 표시창. 클릭 통과, 포커스 안 뺏음, 화면 캡처에서 제외.</summary>
    sealed class OverlayForm : Form
    {
        readonly Label lbl;
        public static readonly Color Green = Color.FromArgb(20, 120, 50), Red = Color.FromArgb(150, 35, 35),
                                     Amber = Color.FromArgb(160, 110, 10), Idle = Color.FromArgb(45, 45, 45);

        public OverlayForm(AppConfig cfg)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Opacity = 0.93;
            BackColor = Idle;
            float k; using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;
            Size = new Size((int)(520 * k), (int)(96 * k));
            Rectangle scr = Screen.PrimaryScreen.Bounds;
            int x = cfg.overlay.x < 0 ? scr.X + (scr.Width - Width) / 2 : scr.X + cfg.overlay.x;
            Location = new Point(x, scr.Y + cfg.overlay.y);
            lbl = new Label
            {
                Dock = DockStyle.Fill, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 4, 4, 4), Font = new Font("Malgun Gothic", 12f, FontStyle.Bold)
            };
            Controls.Add(lbl);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x80000;   // NOACTIVATE | TOOLWINDOW | TRANSPARENT(클릭 통과) | LAYERED
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.ExcludeFromCapture(Handle);
        }

        public void SetState(string status, string text)
        {
            BackColor = status == "need" ? Green : status == "skip" ? Red : status == "unsure" ? Amber : Idle;
            lbl.Text = text;
            if (!Visible) Show();
            Refresh();
        }
    }
}
