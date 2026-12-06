using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace OnceHumanBlueprint
{
    public class AnalysisResult
    {
        public string Status;          // none | need | skip | unsure
        public Judgement J;
        public long Ms;
        public Anchor Anchor;
        public string Detail; public string Raw1;            // 툴팁을 못 찾았을 때 화면에서 읽은 글자
    }

    /// <summary>화면 캡처 + 2단계 분석(툴팁 위치 탐색 -> 툴팁만 확대 OCR).</summary>
    sealed class Scanner
    {
        readonly OcrService ocr;
        readonly AppConfig cfg;
        public Action<string> Trace;
        readonly StringBuilder marks = new StringBuilder();

        public Scanner(OcrService ocr, AppConfig cfg) { this.ocr = ocr; this.cfg = cfg; }

        // ---------------------------------------------------------------- 캡처
        /// <summary>마우스 주변 캡처 영역. 툴팁이 마우스 위로 뒤집혀 뜰 때를 위해 위쪽을 넉넉히.</summary>
        public static Rectangle RegionAround(Point p)
        {
            Rectangle sb = Screen.FromPoint(p).Bounds;
            return Rectangle.Intersect(sb, new Rectangle(p.X - 700, p.Y - 1050, 1400, 1850));
        }

        public static Bitmap Capture(Rectangle rc)
        {
            Bitmap bmp = new Bitmap(rc.Width, rc.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(rc.X, rc.Y, 0, 0, rc.Size, CopyPixelOperation.SourceCopy);
            return bmp;
        }

        /// <summary>화면 변화 감지용 64x48 그리드 샘플(녹색 채널)</summary>
        public static byte[] Sig(Bitmap bmp)
        {
            const int gw = 64, gh = 48;
            byte[] s = new byte[gw * gh];
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int gy = 0; gy < gh; gy++)
                    for (int gx = 0; gx < gw; gx++)
                    {
                        int x = gx * bmp.Width / gw, y = gy * bmp.Height / gh;
                        s[gy * gw + gx] = Marshal.ReadByte(d.Scan0, y * d.Stride + x * 4 + 1);
                    }
            }
            finally { bmp.UnlockBits(d); }
            return s;
        }

        public static int Diff(byte[] a, byte[] b)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 10) n++;
            return n;
        }

        public static int AverageBrightness(byte[] sig) { return (int)sig.Select(x => (int)x).Average(); }

        /// <summary>시작 시 실제 크기의 이미지로 OCR 을 미리 돌려 엔진/JIT/캐시를 데워 둔다 (첫 스캔 지연 완화).</summary>
        public void Warmup(Bitmap unused)
        {
            using (Bitmap w = new Bitmap(1400, 1000, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(w))
                {
                    g.Clear(Color.FromArgb(40, 42, 48));
                    using (Font f = new Font("Malgun Gothic", 22f))
                        for (int i = 0; i < 12; i++) g.DrawString("튜닝 설계도 현재 무기 대미지 +38.1% [34%-50%]", f, Brushes.White, 100, 40 + i * 70);
                }
                ocr.Recognize(w, 1.0);
                using (Bitmap c = w.Clone(new Rectangle(0, 0, 560, 820), w.PixelFormat)) { ocr.Recognize(c, 2.0); ocr.Recognize(c, 3.0); }
            }
        }

        // ---------------------------------------------------------------- 분석
        Judgement ReadTooltip(Bitmap bmp, Anchor title, double[] scales)
        {
            double f = Math.Min(2.0, Math.Max(0.8, title.Height / 26.0));
            int x = (int)Math.Max(0, title.Left - 45 * f), y = (int)Math.Max(0, title.Top - 35 * f);
            int w = (int)Math.Min(bmp.Width - x, 560 * f), h = (int)Math.Min(bmp.Height - y, 820 * f);
            if (w < 50 || h < 50) return null;
            using (Bitmap crop = bmp.Clone(new Rectangle(x, y, w, h), bmp.PixelFormat))
            {
                Judgement best = null;
                List<OcrLineInfo> acc = new List<OcrLineInfo>();
                foreach (double sc in scales)       // 2배로 충분하면 1회로 끝, 아니면 배율을 바꿔 재판독 후 결과 병합
                {
                    List<OcrLineInfo> lines = ocr.Recognize(crop, sc); marks.Append("x" + sc + " OCR; ");
                    if (Trace != null) Trace(string.Format("--- OCR x{0} ---\n{1}", sc, string.Join("\n", lines.Select(l => l.Text).ToArray())));
                    acc.AddRange(lines);
                    best = Parser.Judge(acc, cfg);
                    if (best.Valid) break;
                }
                return best;
            }
        }

        /// <param name="hint">직전 툴팁 위치. 맞으면 1단계 OCR 을 건너뛰어 빠르다.</param>
        /// <param name="deep">수동 스캔: 못 찾으면 1.5배로 한 번 더 탐색</param>
        public AnalysisResult Analyze(Bitmap bmp, Anchor hint, bool deep, Point? cur = null)
        {
            Stopwatch sw = Stopwatch.StartNew(); marks.Clear();
            if (hint != null)
            {
                Judgement b = ReadTooltip(bmp, hint, new double[] { 2.0, 3.0 }); marks.Append("힌트판독 " + sw.ElapsedMilliseconds + "ms; ");
                if (b != null && b.Valid) return new AnalysisResult { Status = b.Status, J = b, Anchor = hint, Ms = sw.ElapsedMilliseconds, Detail = marks.ToString() };
            }
            Anchor title = null, nearTitle = null;
            Judgement nearJ = null;
            List<OcrLineInfo> l1 = null;
            if (cur.HasValue && hint == null)       // 직전 위치(힌트)가 빗나갔다면 툴팁이 다른 곳(예: 커서 위쪽)에 뜬 것이므로 근접 탐색을 건너뛴다
                // 1단계 가속: 커서 오른쪽 아래 작은 영역만 먼저 OCR (픽셀 수 1/3). 못 찾거나 판독이 안 되면 전체 탐색.
            {
                // 툴팁은 커서 오른쪽에 뜨지만 세로 위치는 화면 안에 맞추려고 커서보다 최대 약 700px 위로 올라간다 (진단 캡처 확인)
                int nx = Math.Max(0, cur.Value.X - 150), ny = Math.Max(0, cur.Value.Y - 750);
                int nw = Math.Min(bmp.Width - nx, 850), nh = Math.Min(bmp.Height - ny, 1050);
                if (nw > 200 && nh > 200)
                {
                    using (Bitmap near = bmp.Clone(new Rectangle(nx, ny, nw, nh), bmp.PixelFormat))
                    {
                        List<OcrLineInfo> nl = ocr.Recognize(near, 1.0);
                        if (Trace != null) Trace("--- 근접 탐색 OCR (영역 " + nx + "," + ny + " " + nw + "x" + nh + ") ---\n" + string.Join("\n", nl.Select(l => l.Text).ToArray()));
                        Anchor a = Parser.FindAnchor(nl);
                        if (a != null) title = new Anchor { Left = a.Left + nx, Top = a.Top + ny, Height = a.Height };
                    }
                }
                if (title != null)
                {
                    // 잘린 영역에서 제목 대신 아래쪽 줄이 앵커로 잡혔을 수 있으므로, 판독이 성공할 때만 채택
                    marks.Append("근접탐색 " + sw.ElapsedMilliseconds + "ms; "); Judgement jn = ReadTooltip(bmp, title, new double[] { 2.0, 3.0, 2.5 }); marks.Append("근접판독 " + sw.ElapsedMilliseconds + "ms; ");
                    if (jn != null && jn.Valid) return new AnalysisResult { Status = jn.Status, J = jn, Anchor = title, Ms = sw.ElapsedMilliseconds, Detail = marks.ToString() };
                    nearTitle = title; nearJ = jn;
                    title = null;
                }
            }
            if (title == null)
            {
                l1 = ocr.Recognize(bmp, 1.0); title = Parser.FindAnchor(l1); marks.Append("전체탐색 " + sw.ElapsedMilliseconds + "ms; ");
                // 근접 탐색과 같은 위치를 가리키면 같은 판독을 반복하지 않는다 (OCR 이 가장 비싼 단계)
                if (title != null && nearTitle != null && nearJ != null && Math.Abs(title.Left - nearTitle.Left) < 25 && Math.Abs(title.Top - nearTitle.Top) < 25)
                    return new AnalysisResult { Status = nearJ.Status, J = nearJ, Anchor = title, Ms = sw.ElapsedMilliseconds, Detail = marks.ToString() };
            }
            if (title == null && deep)
            {
                l1 = ocr.Recognize(bmp, 1.5);
                title = Parser.FindAnchor(l1);
            }
            if (title == null)
            {
                string raw1 = string.Join(" | ", l1.Where(l => l.Text.Trim().Length > 1).Take(12).Select(l => l.Text).ToArray());
                return new AnalysisResult { Status = "none", Ms = sw.ElapsedMilliseconds, Detail = marks.ToString(), Raw1 = raw1 };
            }
            Judgement j = ReadTooltip(bmp, title, new double[] { 2.0, 3.0, 2.5 }); marks.Append("판독 " + sw.ElapsedMilliseconds + "ms; ");
            if (j == null) return new AnalysisResult { Status = "none", Ms = sw.ElapsedMilliseconds, Detail = marks.ToString(), Raw1 = "" };
            return new AnalysisResult { Status = j.Status, J = j, Anchor = title, Ms = sw.ElapsedMilliseconds, Detail = marks.ToString() };
        }
    }

    static class Native
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
        [DllImport("kernel32.dll")] public static extern bool AttachConsole(int pid);

        /// <summary>이 창을 화면 캡처에서 제외 (오버레이가 OCR 에 찍히지 않게)</summary>
        public static void ExcludeFromCapture(IntPtr h) { SetWindowDisplayAffinity(h, 0x11); }
    }
}
