using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Once Human 설계도 판별기")]
[assembly: AssemblyProduct("OnceHumanBlueprint")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace OnceHumanBlueprint
{
    static class Program
    {
        public const string Version = "1.0.0";

        [STAThread]
        static int Main(string[] args)
        {
            Log.FilePath = ConfigStore.LogFile;
            Directory.CreateDirectory(ConfigStore.Dir);
            Rules.LoadOverrides(ConfigStore.RulesFile);
            bool noElevate = args.Contains("--no-elevate");

            // ---- 명령줄 테스트 모드: --image 파일 [--out 결과파일] [--verbose]  (설정은 건드리지 않음)
            int ii = Array.IndexOf(args, "--image");
            if (ii >= 0 && ii + 1 < args.Length) return RunImage(args[ii + 1], ArgAfter(args, "--out"), args.Contains("--verbose"));

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // ---- UI 확인용: --shot 파일.png  (창을 그려서 이미지로 저장하고 종료, 설정은 기본값 사용)
            int si = Array.IndexOf(args, "--shot");
            if (si >= 0 && si + 1 < args.Length)
            {
                AppConfig sc = ConfigStore.CreateDefault();
                using (MainForm f = new MainForm(sc, new Scanner(new OcrService("ko"), sc)))
                {
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-3000, 0);
                    f.Show(); Application.DoEvents(); Thread.Sleep(300); Application.DoEvents();
                    using (Bitmap b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height)); b.Save(args[si + 1], ImageFormat.Png); }
                }
                return 0;
            }

            // ---- 한 번에 하나만 실행 (두 창이 같은 단축키에 반응/설정 덮어쓰기 방지)
            bool created;
            using (Mutex mx = new Mutex(true, "OnceHumanBlueprintScanner_v1", out created))
            {
                if (!created)
                {
                    MessageBox.Show("이미 실행 중입니다. 작업 표시줄의 기존 창을 사용하세요.", "Once Human 설계도 판별기", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                AppConfig cfg = ConfigStore.Load();

                // ---- 게임이 관리자 권한이면 일반 권한 프로그램은 단축키/오버레이가 막히므로 관리자 권한으로 재실행
                if (cfg.runAsAdmin && !noElevate && !IsAdmin())
                {
                    try
                    {
                        mx.ReleaseMutex();
                        ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" };
                        Process.Start(psi);
                        return 0;
                    }
                    catch (Exception)
                    {
                        Log.Write("관리자 권한 요청이 취소되어 일반 권한으로 실행합니다. (게임이 관리자 권한이면 단축키가 안 먹을 수 있음)");
                        mx.WaitOne();
                    }
                }

                OcrService ocr;
                try { ocr = new OcrService("ko"); }
                catch (Exception e)
                {
                    MessageBox.Show(e.Message, "Once Human 설계도 판별기", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs ev) { Log.Write("예기치 않은 오류: " + ev.Exception.Message); };
                Application.Run(new MainForm(cfg, new Scanner(ocr, cfg)));
                return 0;
            }
        }

        static string ArgAfter(string[] a, string key)
        {
            int i = Array.IndexOf(a, key);
            return (i >= 0 && i + 1 < a.Length) ? a[i + 1] : null;
        }

        static bool IsAdmin()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        static int RunImage(string path, string outFile, bool verbose)
        {
            StringBuilder sb = new StringBuilder();
            int code = 0;
            try
            {
                AppConfig cfg = ConfigStore.CreateDefault();           // 테스트는 항상 기본 설정으로 (사용자 설정에 영향받지 않게)
                string cfgPath = ArgAfter(Environment.GetCommandLineArgs(), "--config");
                if (cfgPath != null) cfg = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<AppConfig>(File.ReadAllText(cfgPath, Encoding.UTF8));
                OcrService ocr = new OcrService("ko");
                Scanner sc = new Scanner(ocr, cfg);
                if (verbose) sc.Trace = delegate(string s) { sb.AppendLine(s); };
                using (Bitmap src = new Bitmap(path))
                using (Bitmap bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, src.Width, src.Height);
                    AnalysisResult r = sc.Analyze(bmp, null, true);
                    if (r.Status == "none") sb.AppendLine("NONE  (읽은 글자: " + r.Raw1 + ")");
                    else sb.AppendLine(Parser.Format(r.J));
                    sb.AppendLine("(" + r.Ms + " ms)");
                }
            }
            catch (Exception e) { sb.AppendLine("ERROR: " + e); code = 2; }
            if (outFile != null) File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
            else { Native.AttachConsole(-1); Console.OutputEncoding = Encoding.UTF8; Console.Write(sb.ToString()); }
            return code;
        }
    }
}
