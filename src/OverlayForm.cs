using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace OnceHumanBlueprint
{
    /// <summary>게임 위에 뜨는 결과 표시창(판정 + 수치 퍼센트 막대). 클릭 통과, 포커스 안 뺏음, 화면 캡처에서 제외.</summary>
    sealed class OverlayForm : Form
    {
        public static readonly Color Green = Color.FromArgb(20, 120, 50), Red = Color.FromArgb(150, 35, 35),
                                     Amber = Color.FromArgb(160, 110, 10), Idle = Color.FromArgb(45, 45, 45);

        readonly Font fHead = new Font("Malgun Gothic", 13f, FontStyle.Bold), fRow = new Font("Malgun Gothic", 10.5f, FontStyle.Bold),
                      fSmall = new Font("Malgun Gothic", 9f);
        readonly float k;                 // DPI 배율
        string message = "";              // 판정이 없을 때 (스캔 중, 안내 문구)
        Judgement result;
        long ms;
        int minPercent;

        int S(int px) { return (int)Math.Round(px * k); }

        public OverlayForm(AppConfig cfg)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Opacity = 0.93;
            BackColor = Idle;
            using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;
            Size = new Size(S(520), S(96));
            Rectangle scr = Screen.PrimaryScreen.Bounds;
            int x = cfg.overlay.x < 0 ? scr.X + (scr.Width - Width) / 2 : scr.X + cfg.overlay.x;
            Location = new Point(x, scr.Y + cfg.overlay.y);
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

        /// <summary>문구만 표시</summary>
        public void SetState(string status, string text)
        {
            result = null; message = text;
            Present(status, S(96));
        }

        /// <summary>판정 결과 + 수치별 퍼센트 막대 표시</summary>
        public void SetResult(Judgement j, long elapsedMs, int min)
        {
            result = j; ms = elapsedMs; minPercent = min;
            Present(j.Status, S(36 + j.Stats.Count * 26 + 30));
        }

        void Present(string status, int height)
        {
            BackColor = status == "need" ? Green : status == "skip" ? Red : status == "unsure" ? Amber : Idle;
            Height = height;
            if (!Visible) Show();
            Invalidate();
            Update();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (result == null)
            {
                using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                    g.DrawString(message, fHead, Brushes.White, new RectangleF(S(10), 0, Width - S(14), Height), sf);
                return;
            }
            string tag = result.Status == "need" ? "필요" : result.Status == "skip" ? "불필요" : "판독불가";
            string mod = result.Style != null ? string.Format("{0} {1}({2})", result.Weapon, result.Style, result.Effect) : "?";
            g.DrawString(tag + "  " + mod, fHead, Brushes.White, S(10), S(6));

            int barX = S(176), barW = Width - barX - S(64);
            using (Brush track = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            using (Brush low = new SolidBrush(Color.FromArgb(255, 170, 60)))
            using (Pen mark = new Pen(Color.FromArgb(255, 230, 0), Math.Max(1, S(2))))
            {
                int y = S(36);
                foreach (Stat t in result.Stats)
                {
                    g.DrawString(t.Kind + " " + t.Value + "%", fRow, Brushes.White, S(10), y + S(2));
                    g.FillRectangle(track, barX, y + S(5), barW, S(14));
                    int fw = (int)(barW * Math.Min(100, Math.Max(0, t.Pct)) / 100.0);
                    g.FillRectangle(t.Pct >= minPercent ? Brushes.White : low, barX, y + S(5), fw, S(14));
                    if (minPercent > 0)
                    {
                        int mx = barX + (int)(barW * minPercent / 100.0);
                        g.DrawLine(mark, mx, y + S(2), mx, y + S(22));
                    }
                    g.DrawString(t.Pct + "%", fRow, Brushes.White, barX + barW + S(8), y + S(2));
                    y += S(26);
                }
                g.DrawString(result.Reason + "  (" + ms + "ms)", fSmall, Brushes.White, new RectangleF(S(10), y + S(3), Width - S(14), S(22)));
            }
        }
    }
}
