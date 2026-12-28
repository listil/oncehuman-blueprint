using System.Text;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace OnceHumanBlueprint
{
    sealed class DbPanel : Panel { public DbPanel() { DoubleBuffered = true; ResizeRedraw = true; } }


    sealed class MainForm : Form
    {
        // ---- 테마
        static Color RGB(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        static readonly Color cBg = RGB(30, 31, 36), cPanel = RGB(42, 44, 52), cText = RGB(232, 232, 236), cDim = RGB(150, 153, 162),
            cLine = RGB(66, 69, 80), cGreen = RGB(36, 140, 80), cRed = RGB(168, 52, 52), cAmber = RGB(176, 126, 20),
            cIdle = RGB(52, 54, 64), cAccent = RGB(64, 98, 180);
        readonly Font fN = new Font("Malgun Gothic", 10f), fB = new Font("Malgun Gothic", 10f, FontStyle.Bold),
            fS = new Font("Malgun Gothic", 8.5f), fT = new Font("Malgun Gothic", 20f, FontStyle.Bold);
        readonly Brush brText = new SolidBrush(cText), brTrack = new SolidBrush(RGB(20, 21, 25)),
            brOk = new SolidBrush(RGB(80, 200, 120)), brBad = new SolidBrush(RGB(225, 90, 90));
        readonly Pen penMark = new Pen(Color.White, 2);

        readonly AppConfig cfg;
        readonly Scanner scanner;
        readonly OverlayForm overlay;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly float k;                                   // DPI 배율

        // ---- 컨트롤
        DbPanel card, statsPanel;
        Label cardTitle, cardSub;
        NumericUpDown num;
        CheckBox chkAuto, chkSound;
        Button navMods, navLog;
        FlowLayoutPanel flow;
        TextBox logBox;
        Label modSummary;
        Button cardAction, bClear;
        bool loading = true;

        // ---- 상태
        Judgement last;
        int vkScan, vkAuto;
        bool kScan, kAuto;
        int busy;                                           // 0/1
        byte[] prevSig; int stable; bool done;
        double offX, offY, offH; bool hasOff;
        DateTime hideAt = DateTime.MaxValue;

        int S(int px) { return (int)Math.Round(px * k); }

        public MainForm(AppConfig cfg, Scanner scanner)
        {
            this.cfg = cfg; this.scanner = scanner;
            using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;
            vkScan = ParseKey(cfg.hotkeys.scan, Keys.F8); vkAuto = ParseKey(cfg.hotkeys.auto, Keys.F9);

            Text = "Once Human 설계도 판별기 v" + Program.Version;
            Font = fN; BackColor = cBg; ForeColor = cText;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(S(960), wa.Width - 40), Math.Min(S(820), wa.Height - 40));
            MinimumSize = new Size(S(560), S(460));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            overlay = new OverlayForm(cfg);
            overlay.CreateControl();
            Log.Line += OnLogLine;

            timer.Interval = cfg.tickMs;
            timer.Tick += OnTick;
            Shown += delegate { loading = false; timer.Start(); ThreadPool.QueueUserWorkItem(delegate { try { using (Bitmap w = new Bitmap(300, 120)) scanner.Warmup(w); } catch { } }); Log.Write(string.Format("실행 중 - [{0}] 스캔 / [{1}] 자동 감지 켜기·끄기", cfg.hotkeys.scan, cfg.hotkeys.auto)); };
            FormClosed += delegate { timer.Stop(); Log.Line -= OnLogLine; overlay.Close(); };
        }

        static int ParseKey(string name, Keys def)
        {
            try { return (int)Enum.Parse(typeof(Keys), name, true); } catch { return (int)def; }
        }

        // ================================================================= UI 구성
        void StyleButton(Button b)
        {
            b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = cLine; b.BackColor = cPanel; b.ForeColor = cText;
            b.Cursor = Cursors.Hand; b.Font = fN; b.FlatAppearance.MouseOverBackColor = RGB(58, 61, 72);
        }

        void BuildUi()
        {
            // ---- 결과 카드
            card = new DbPanel { Dock = DockStyle.Top, Height = S(176), BackColor = cIdle, Padding = new Padding(S(18), S(10), S(18), S(8)) };
            cardTitle = new Label { Dock = DockStyle.Top, Height = S(50), Font = fT, ForeColor = Color.White, Text = "대기 중", TextAlign = ContentAlignment.MiddleLeft };
            cardSub = new Label
            {
                Dock = DockStyle.Top, Height = S(30), Font = fB, ForeColor = RGB(235, 235, 240), TextAlign = ContentAlignment.MiddleLeft,
                Text = string.Format("설계도에 마우스를 올리고 [{0}] 키를 누르세요", cfg.hotkeys.scan)
            };
            statsPanel = new DbPanel { Dock = DockStyle.Fill };
            statsPanel.Paint += PaintStats;
            card.Controls.Add(statsPanel); card.Controls.Add(cardSub); card.Controls.Add(cardTitle);
            cardAction = new Button { Visible = false, Size = new Size(S(150), S(32)), Anchor = AnchorStyles.Top | AnchorStyles.Right, Text = "" };
            StyleButton(cardAction); cardAction.BackColor = RGB(0, 0, 0); cardAction.ForeColor = Color.White; cardAction.FlatAppearance.BorderColor = Color.White;
            cardAction.Location = new Point(card.Width - S(150) - S(18), S(16));
            cardAction.Click += delegate
            {
                if (last == null || !last.Valid || last.Style == null) return;
                SetModule(last.Weapon, last.Module, !cfg.IsWanted(last.Weapon, last.Module));
            };
            card.Controls.Add(cardAction); cardAction.BringToFront();

            // ---- 옵션 줄
            FlowLayoutPanel bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, Height = S(54), WrapContents = false, Padding = new Padding(S(12), S(10), S(8), S(6)), BackColor = cBg
            };
            Label l1 = new Label { Text = "최소 수치", AutoSize = true, Margin = new Padding(0, S(6), S(4), 0) };
            num = new NumericUpDown
            {
                Minimum = 0, Maximum = 100, Value = cfg.minPercent, Width = S(64), BackColor = cPanel, ForeColor = cText,
                BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, S(3), S(2), 0)
            };
            num.ValueChanged += delegate { if (loading) return; cfg.minPercent = (int)num.Value; Save(); statsPanel.Invalidate(); };
            Label l1b = new Label { Text = "% 이상", AutoSize = true, Margin = new Padding(0, S(6), S(16), 0), ForeColor = cDim };
            chkAuto = new CheckBox
            {
                Text = "자동 감지 (" + cfg.hotkeys.auto + ")", Checked = cfg.autoScan, AutoSize = true, Margin = new Padding(0, S(5), S(14), 0)
            };
            chkAuto.CheckedChanged += delegate
            {
                cfg.autoScan = chkAuto.Checked; prevSig = null; stable = 0; done = false;
                if (!loading)
                {
                    Save();
                    string msg = cfg.autoScan ? "자동 감지 ON" : "자동 감지 OFF - " + cfg.hotkeys.scan + " 키로 스캔";
                    Log.Write(msg); overlay.SetState("idle", msg); hideAt = DateTime.Now.AddSeconds(2);
                }
            };
            chkSound = new CheckBox { Text = "필요 시 소리", Checked = cfg.sound, AutoSize = true, Margin = new Padding(0, S(5), S(20), 0) };
            chkSound.CheckedChanged += delegate { if (loading) return; cfg.sound = chkSound.Checked; Save(); };
            chkSound.Margin = new Padding(0, S(5), S(14), 0);
            CheckBox chkDiag = new CheckBox { Text = "진단 저장", Checked = cfg.debugCapture, AutoSize = true, Margin = new Padding(0, S(5), S(4), 0) };
            chkDiag.CheckedChanged += delegate
            {
                cfg.debugCapture = chkDiag.Checked;
                if (!loading) { Save(); Log.Write(cfg.debugCapture ? "진단 저장 ON - F8 스캔마다 캡처/OCR 원문 저장: " + DiagDir : "진단 저장 OFF"); }
            };
            Button bDiag = new Button { Text = "폴더", Size = new Size(S(56), S(30)), Margin = new Padding(0, 0, S(14), 0) };
            StyleButton(bDiag);
            bDiag.Click += delegate { try { Directory.CreateDirectory(DiagDir); Process.Start("explorer.exe", DiagDir); } catch { } };
            bar.Controls.AddRange(new Control[] { l1, num, l1b, chkAuto, chkSound, chkDiag, bDiag });

            // ---- 탭
            Panel nav = new Panel { Dock = DockStyle.Top, Height = S(40), BackColor = cBg };
            navMods = new Button { Text = "필요 모듈", Location = new Point(S(12), S(4)), Size = new Size(S(110), S(32)) };
            navLog = new Button { Text = "로그", Location = new Point(S(128), S(4)), Size = new Size(S(90), S(32)) };
            StyleButton(navMods); StyleButton(navLog);
            modSummary = new Label { AutoSize = true, ForeColor = cDim, Font = fS, Location = new Point(S(232), S(13)) };
            bClear = new Button { Text = "모두 지우기", Size = new Size(S(96), S(28)), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            StyleButton(bClear); bClear.Font = fS;
            bClear.Location = new Point(nav.Width - S(96) - S(14), S(6));
            nav.Controls.Add(navMods); nav.Controls.Add(navLog); nav.Controls.Add(modSummary); nav.Controls.Add(bClear);

            Panel content = new Panel { Dock = DockStyle.Fill, BackColor = cBg };
            flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(S(8), S(6), S(8), S(8)), BackColor = cBg };
            logBox = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, WordWrap = true,
                BackColor = RGB(22, 23, 27), ForeColor = RGB(215, 215, 222), Font = fS, BorderStyle = BorderStyle.None, Visible = false
            };
            content.Controls.Add(logBox); content.Controls.Add(flow);
            navMods.Click += delegate { ShowPage(true); };
            navLog.Click += delegate { ShowPage(false); };

            // ---- 하단 안내
            Label footer = new Label
            {
                Dock = DockStyle.Bottom, Height = S(30), ForeColor = cDim, Font = fS, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(14), 0, 0, 0),
                Text = string.Format("[{0}] 스캔   ·   [{1}] 자동 감지 켜기/끄기   ·   필요 목록에 있는 모듈만 \"필요\"로 판정   ·   설정은 자동 저장", cfg.hotkeys.scan, cfg.hotkeys.auto)
            };

            // Dock 순서: 마지막에 추가한 것이 가장 바깥(위쪽)을 차지
            Controls.Add(content); Controls.Add(footer); Controls.Add(nav); Controls.Add(bar); Controls.Add(card);

            // ---- 무기별 필요 모듈 (칩 + 추가 메뉴)
            flow.Resize += delegate { ResizeRows(); };
            bClear.Click += delegate
            {
                if (MessageBox.Show("필요 모듈을 모두 지울까요?", "확인", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                cfg.wanted.Clear(); Save(); RebuildModules(); RefreshCardAction();
            };
            RebuildModules();
            ShowPage(true);
        }

        static readonly string[] WeaponOrder = { "산탄총", "소총", "저격총", "권총", "기관단총", "기관총", "석궁" };
        static readonly string[] EffectOrder = { "크리", "크뎀", "약점", "원소" };

        void ResizeRows()
        {
            foreach (Control c in flow.Controls) c.Width = Math.Max(S(300), flow.ClientSize.Width - S(24));
        }

        void SetModule(string weapon, string module, bool on)
        {
            cfg.SetWanted(weapon, module, on);
            cfg.AddToCatalog(weapon, module);
            Save();
            RebuildModules();
            RefreshCardAction();
        }

        /// <summary>무기마다 한 줄. 필요한 모듈만 칩으로 보여주고(클릭하면 제거), '+ 추가' 로 스타일/효과를 골라 추가.</summary>
        void RebuildModules()
        {
            flow.SuspendLayout();
            foreach (Control c in flow.Controls.Cast<Control>().ToArray()) { flow.Controls.Remove(c); c.Dispose(); }
            int total = 0;
            List<string> weapons = new List<string>(WeaponOrder);
            foreach (string w in cfg.wanted.Keys) if (!weapons.Contains(w)) weapons.Add(w);
            foreach (string weapon in weapons)
            {
                List<string> mods;
                if (!cfg.wanted.TryGetValue(weapon, out mods)) mods = new List<string>();
                total += mods.Count;
                FlowLayoutPanel row = new FlowLayoutPanel
                {
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = cPanel, WrapContents = true,
                    Margin = new Padding(S(4), S(3), S(4), S(3)), Padding = new Padding(S(10), S(8), S(8), S(8)), Width = Math.Max(S(300), flow.ClientSize.Width - S(24))
                };
                row.Controls.Add(new Label { Text = weapon, Font = fB, ForeColor = cText, Width = S(84), Height = S(30), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, S(6), 0) });
                foreach (string m in mods.OrderBy(x => x))
                {
                    string w = weapon, mm = m;
                    Button chip = new Button { Text = m + "  ✕", AutoSize = true, Height = S(30), Margin = new Padding(0, 0, S(6), S(2)), Padding = new Padding(S(6), 0, S(6), 0) };
                    StyleButton(chip); chip.BackColor = RGB(46, 84, 150); chip.FlatAppearance.BorderColor = RGB(86, 124, 200); chip.FlatAppearance.MouseOverBackColor = RGB(168, 60, 60);
                    chip.Click += delegate { SetModule(w, mm, false); };
                    row.Controls.Add(chip);
                }
                Button add = new Button { Text = "+ 추가", Size = new Size(S(72), S(30)), Margin = new Padding(0, 0, 0, S(2)) };
                StyleButton(add); add.ForeColor = RGB(140, 180, 255);
                string wn = weapon;
                add.Click += delegate { ShowAddMenu(wn, add); };
                row.Controls.Add(add);
                flow.Controls.Add(row);
            }
            flow.ResumeLayout(true);
            modSummary.Text = "필요 모듈 " + total + "개";
        }

        void ShowAddMenu(string weapon, Control anchor)
        {
            ContextMenuStrip menu = new ContextMenuStrip { BackColor = cPanel, ForeColor = cText, ShowCheckMargin = false, ShowImageMargin = false, Font = fN };
            foreach (string style in Rules.KnownStyles.OrderBy(s => s))
            {
                ToolStripMenuItem si = new ToolStripMenuItem(style) { BackColor = cPanel, ForeColor = cText };
                foreach (string eff in EffectOrder)
                {
                    string mod = style + "(" + eff + ")", w = weapon;
                    bool on = cfg.IsWanted(weapon, mod);
                    ToolStripMenuItem ei = new ToolStripMenuItem((on ? "✔ " : "    ") + eff) { BackColor = cPanel, ForeColor = on ? RGB(120, 220, 150) : cText };
                    ei.Click += delegate { SetModule(w, mod, !cfg.IsWanted(w, mod)); };
                    si.DropDownItems.Add(ei);
                }
                si.DropDown.BackColor = cPanel;
                menu.Items.Add(si);
            }
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        // ---- 결과 카드의 빠른 추가/제거 버튼 (스캔한 모듈을 바로 목록에 넣거나 뺀다)
        void RefreshCardAction()
        {
            if (cardAction == null) return;
            if (last == null || !last.Valid || last.Style == null) { cardAction.Visible = false; return; }
            bool wanted = cfg.IsWanted(last.Weapon, last.Module);
            bool ok = wanted && last.Stats.All(s => s.Pct >= cfg.minPercent);
            last.Status = ok ? "need" : "skip";
            last.Reason = ok ? "필요 모듈 + 수치 충족" : (wanted ? "수치 미달" : "필요 목록에 없는 모듈");
            cardAction.Text = wanted ? "필요 목록에서 제거" : "필요 목록에 추가";
            cardAction.Visible = true;
            UpdateCard(last.Status, last, null);
        }

        void ShowPage(bool mods)
        {
            flow.Visible = mods; logBox.Visible = !mods;
            navMods.BackColor = mods ? cAccent : cPanel; navLog.BackColor = mods ? cPanel : cAccent;
            if (!mods) { logBox.SelectionStart = logBox.TextLength; logBox.ScrollToCaret(); }
        }

        void Save() { ConfigStore.Save(cfg); }

        // ================================================================= 결과 카드 / 로그
        void PaintStats(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            if (last == null || last.Stats == null) return;
            int i = 0;
            foreach (Stat t in last.Stats)
            {
                int y = S(4 + i * 30);
                g.DrawString(string.Format("{0}  {1}%  [{2}-{3}]", t.Kind, t.Value, t.Lo, t.Hi), fN, brText, 0, y);
                int x0 = S(270), w = Math.Max(S(60), statsPanel.Width - x0 - S(70));
                g.FillRectangle(brTrack, x0, y + S(5), w, S(14));
                int fw = (int)(w * Math.Min(100, Math.Max(0, t.Pct)) / 100.0);
                g.FillRectangle(t.Pct >= cfg.minPercent ? brOk : brBad, x0, y + S(5), fw, S(14));
                if (cfg.minPercent > 0)
                {
                    int mx = x0 + (int)(w * cfg.minPercent / 100.0);
                    g.DrawLine(penMark, mx, y + S(2), mx, y + S(22));
                }
                g.DrawString(t.Pct + "%", fB, brText, x0 + w + S(8), y);
                i++;
            }
        }

        void UpdateCard(string status, Judgement j, string note)
        {
            card.BackColor = status == "need" ? cGreen : status == "skip" ? cRed : status == "unsure" ? cAmber : cIdle;
            cardTitle.Text = status == "need" ? "필요" : status == "skip" ? "불필요" : status == "unsure" ? "판독 불가" : "대기 중";
            if (j != null)
            {
                string mod = j.Style != null ? string.Format("{0}  ·  {1}({2})", j.Weapon, j.Style, j.Effect) : "모듈 판독 실패";
                cardSub.Text = mod + "      " + j.Reason + (note != null ? "      " + note : "");
            }
            else if (note != null) cardSub.Text = note;
            statsPanel.Invalidate();
        }

        void OnLogLine(string line)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(new Action<string>(OnLogLine), line); } catch { } return; }
            logBox.AppendText(line + "\r\n");
            if (logBox.Lines.Length > 500) logBox.Lines = logBox.Lines.Skip(logBox.Lines.Length - 300).ToArray();
        }

        // ================================================================= 스캔 (단축키 / 자동)
        void OnTick(object sender, EventArgs e)
        {
            try
            {
                bool kd = (Native.GetAsyncKeyState(vkScan) & 0x8000) != 0;
                bool scanNow = kd && !kScan; kScan = kd;
                bool ka = (Native.GetAsyncKeyState(vkAuto) & 0x8000) != 0;
                if (ka && !kAuto) chkAuto.Checked = !chkAuto.Checked;
                kAuto = ka;

                if (scanNow)
                {
                    if (Interlocked.CompareExchange(ref busy, 1, 0) == 0)
                    {
                        overlay.SetState("idle", "스캔 중...");
                        Point p = Cursor.Position;
                        ThreadPool.QueueUserWorkItem(delegate { ManualScan(p); });
                    }
                    return;
                }
                if (!cfg.autoScan)
                {
                    if (DateTime.Now > hideAt && overlay.Visible) { overlay.Hide(); hideAt = DateTime.MaxValue; }
                    return;
                }
                if (busy != 0) return;

                // 자동 감지: 화면이 멈춘(마우스 정지 + 툴팁 페이드 종료) 뒤 한 번만 분석
                Point cp = Cursor.Position;
                Rectangle rc = Scanner.RegionAround(cp);
                if (rc.Width < 100 || rc.Height < 100) return;
                Bitmap bmp = Scanner.Capture(rc);
                byte[] sig = Scanner.Sig(bmp);
                int d = prevSig != null ? Scanner.Diff(sig, prevSig) : 9999;
                prevSig = sig;
                if (d > 6) { stable = 0; done = false; bmp.Dispose(); return; }
                stable++;
                if (stable >= 2 && !done && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
                {
                    done = true;
                    ThreadPool.QueueUserWorkItem(delegate { Analyze(bmp, cp, rc, false); });
                }
                else bmp.Dispose();
            }
            catch (Exception ex) { Log.Write("오류: " + ex.Message); Interlocked.Exchange(ref busy, 0); }
        }

        void ManualScan(Point p)
        {
            Bitmap bmp = null;
            try
            {
                Rectangle rc = Scanner.RegionAround(p);
                bmp = Scanner.Capture(rc);
                byte[] ps = Scanner.Sig(bmp);
                for (int i = 0; i < 8; i++)      // 툴팁 페이드인/애니메이션이 끝나 화면이 안정될 때까지 대기 (최대 약 0.7초)
                {
                    Thread.Sleep(50);
                    Bitmap b2 = Scanner.Capture(rc);
                    byte[] s2 = Scanner.Sig(b2);
                    int dd = Scanner.Diff(s2, ps);
                    bmp.Dispose(); bmp = b2; ps = s2;
                    if (dd <= 3) break;
                }
                Log.Write(string.Format("{0} 입력 - 캡처 {1}x{2}, 평균밝기 {3} (0에 가까우면 게임 화면이 캡처 안 됨)", cfg.hotkeys.scan, rc.Width, rc.Height, Scanner.AverageBrightness(ps)));
                Analyze(bmp, p, rc, true);
            }
            catch (Exception ex) { Log.Write("오류: " + ex.Message); Interlocked.Exchange(ref busy, 0); if (bmp != null) bmp.Dispose(); }
        }

        public static string DiagDir { get { return Path.Combine(ConfigStore.Dir, "captures"); } }

        /// <summary>진단용: 캡처 원본(png) + OCR 원문/판정/단계 시간(txt)을 같은 이름으로 저장. 최근 40건만 유지.</summary>
        void SaveDiag(Bitmap bmp, Point p, Rectangle rc, Anchor hint, AnalysisResult r, string trace)
        {
            try
            {
                Directory.CreateDirectory(DiagDir);
                string name = Path.Combine(DiagDir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
                bmp.Save(name + ".png", ImageFormat.Png);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("커서 " + p.X + "," + p.Y + "  캡처영역 " + rc + "  힌트 " + (hint != null ? "있음" : "없음"));
                sb.AppendLine("결과: " + r.Status + "  " + r.Ms + "ms");
                if (r.J != null) sb.AppendLine(Parser.Format(r.J));
                sb.AppendLine("단계: " + r.Detail);
                if (r.Anchor != null) sb.AppendLine(string.Format("앵커 L{0:0} T{1:0} H{2:0}", r.Anchor.Left, r.Anchor.Top, r.Anchor.Height));
                if (r.Raw1 != null) sb.AppendLine("1단계 OCR: " + r.Raw1);
                sb.AppendLine(); sb.AppendLine(trace);
                File.WriteAllText(name + ".txt", sb.ToString(), new UTF8Encoding(false));
                Log.Write("  진단 저장: " + Path.GetFileName(name) + ".png/.txt");
                string[] olds = Directory.GetFiles(DiagDir, "*.png").OrderBy(f => f).ToArray();
                for (int i = 0; i < olds.Length - 40; i++) { File.Delete(olds[i]); File.Delete(Path.ChangeExtension(olds[i], ".txt")); }
            }
            catch (Exception ex) { Log.Write("진단 저장 실패: " + ex.Message); }
        }

        /// <summary>작업 스레드에서 분석 -> UI 스레드로 결과 전달. bmp 는 여기서 해제한다.</summary>
        void Analyze(Bitmap bmp, Point p, Rectangle rc, bool manual)
        {
            AnalysisResult r = null; bool failed = false;
            try
            {
                Anchor hint = null;
                if (hasOff) hint = new Anchor { Left = p.X - rc.X + offX, Top = p.Y - rc.Y + offY, Height = offH };
                bool diag = manual && cfg.debugCapture;
                StringBuilder tb = new StringBuilder();
                scanner.Trace = diag ? (Action<string>)delegate(string s) { tb.AppendLine(s); } : null;
                r = scanner.Analyze(bmp, hint, manual, new Point(p.X - rc.X, p.Y - rc.Y));
                scanner.Trace = null;
                if (r.Anchor != null) { offX = r.Anchor.Left - (p.X - rc.X); offY = r.Anchor.Top - (p.Y - rc.Y); offH = r.Anchor.Height; hasOff = true; }
                if (diag) SaveDiag(bmp, p, rc, hint, r, tb.ToString());
            }
            catch (Exception ex) { Log.Write("분석 오류: " + ex.Message); failed = true; }
            finally { bmp.Dispose(); }
            if (failed || IsDisposed) { Interlocked.Exchange(ref busy, 0); return; }
            try { BeginInvoke(new Action(delegate { ShowResult(r, manual); })); }
            catch { Interlocked.Exchange(ref busy, 0); }
        }

        void ShowResult(AnalysisResult r, bool manual)
        {
            try
            {
                if (r.Status == "none")
                {
                    string msg = string.Format("설계도 툴팁을 찾지 못했습니다 ({0}ms)", r.Ms);
                    if (manual)
                    {
                        last = null; cardAction.Visible = false;          // 이전 설계도의 수치 막대/추가·제거 버튼이 남지 않게 한다
                        overlay.SetState("idle", msg);
                        UpdateCard("idle", null, msg);
                        Log.Write("툴팁을 찾지 못함 (" + r.Ms + "ms)");
                        Log.Write("  화면에서 읽은 글자: " + r.Raw1);
                    }
                    else if (overlay.Visible) overlay.Hide();
                }
                else
                {
                    Judgement j = r.J;
                    last = j;
                    string text = Parser.Format(j) + "  (" + r.Ms + "ms)";
                    overlay.SetResult(j, r.Ms, cfg.minPercent);
                    UpdateCard(j.Status, j, "(" + r.Ms + "ms)");
                    cardAction.Visible = j.Valid && j.Style != null;
                    if (cardAction.Visible) cardAction.Text = cfg.IsWanted(j.Weapon, j.Module) ? "필요 목록에서 제거" : "필요 목록에 추가";
                    Log.Write(text.Replace("\n", " / "));
                    if (!string.IsNullOrEmpty(r.Detail)) Log.Write("  단계: " + r.Detail);
                    if (j.Status == "unsure")
                    {
                        string raw = string.Join(" | ", j.Raw.Split('\n').Where(s => s.Trim().Length > 1).Take(14).ToArray());
                        Log.Write("  OCR 원문: " + raw);
                    }
                    if (j.Status == "need" && cfg.sound) ThreadPool.QueueUserWorkItem(delegate { try { Console.Beep(1100, 70); } catch { } });
                }
                hideAt = DateTime.Now.AddSeconds(cfg.autoScan ? 3600 : cfg.overlaySeconds);
            }
            finally { Interlocked.Exchange(ref busy, 0); }
        }
    }
}
