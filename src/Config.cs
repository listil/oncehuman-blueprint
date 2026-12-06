using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace OnceHumanBlueprint
{
    public class HotkeyCfg { public string scan = "F8"; public string auto = "F9"; }
    public class OverlayCfg { public int x = -1; public int y = 8; }

    public class AppConfig
    {
        public int minPercent = 0;
        public bool sound = true;
        public int tickMs = 60;
        public bool autoScan = false;
        public double overlaySeconds = 4;
        public bool runAsAdmin = true;
        public bool debugCapture = false;
        public HotkeyCfg hotkeys = new HotkeyCfg();
        public OverlayCfg overlay = new OverlayCfg();
        public Dictionary<string, List<string>> wanted = new Dictionary<string, List<string>>();
        public Dictionary<string, List<string>> catalog = new Dictionary<string, List<string>>();

        public bool IsWanted(string weapon, string module)
        {
            List<string> l;
            return wanted.TryGetValue(weapon, out l) && l.Contains(module);
        }
        public bool InCatalog(string weapon, string module)
        {
            List<string> l;
            return catalog.TryGetValue(weapon, out l) && l.Contains(module);
        }
        public void AddToCatalog(string weapon, string module)
        {
            List<string> l;
            if (!catalog.TryGetValue(weapon, out l)) { l = new List<string>(); catalog[weapon] = l; }
            if (!l.Contains(module)) l.Add(module);
        }
        public void SetWanted(string weapon, string module, bool on)
        {
            List<string> l;
            if (!wanted.TryGetValue(weapon, out l)) { l = new List<string>(); wanted[weapon] = l; }
            if (on) { if (!l.Contains(module)) l.Add(module); } else l.Remove(module);
        }
    }

    static class ConfigStore
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OnceHumanBlueprint");
        public static readonly string ConfigFile = Path.Combine(Dir, "config.json");
        public static readonly string RulesFile = Path.Combine(Dir, "rules.json");
        public static readonly string LogFile = Path.Combine(Dir, "scan.log");
        static readonly object gate = new object();

        // 무기별 기본 모듈 목록 (스타일 × 효과). 게임에서 새 모듈이 나오면 자동으로 추가된다.
        static readonly string[] Effects = { "크리", "크뎀", "약점", "원소" };
        static readonly string[][] DefaultStyles = new string[][] {
            new string[] { "산탄총", "속사", "대형", "소형" },
            new string[] { "소총", "대형", "정밀", "속사" },
            new string[] { "저격총", "속사", "안정" },
            new string[] { "권총", "속사", "정밀" },
            new string[] { "기관단총", "대형", "돌격", "소형" },
            new string[] { "기관총", "풀장전", "속사", "안정", "돌격" },
            new string[] { "석궁", "정밀", "휴대용" }
        };
        // 기본으로 체크되는 "필요" 모듈
        static readonly string[][] DefaultWanted = new string[][] {
            new string[] { "산탄총", "속사(원소)", "속사(크리)", "대형(크리)" },
            new string[] { "소총", "대형(원소)", "정밀(크리)", "속사(원소)" },
            new string[] { "저격총", "속사(원소)", "속사(크리)", "속사(약점)", "안정(원소)", "안정(크리)" },
            new string[] { "권총", "속사(원소)", "속사(크리)" },
            new string[] { "기관단총", "대형(크리)", "돌격(크리)", "대형(원소)" },
            new string[] { "기관총", "풀장전(크리)", "속사(크리)", "안정(크리)", "속사(원소)", "안정(원소)" },
            new string[] { "석궁", "정밀(크리)", "휴대용(크리)" }
        };

        public static AppConfig CreateDefault()
        {
            AppConfig c = new AppConfig();
            foreach (string[] w in DefaultStyles)
                for (int i = 1; i < w.Length; i++)
                    foreach (string e in Effects) c.AddToCatalog(w[0], w[i] + "(" + e + ")");
            foreach (string[] w in DefaultWanted)
                for (int i = 1; i < w.Length; i++) { c.SetWanted(w[0], w[i], true); c.AddToCatalog(w[0], w[i]); }
            return c;
        }

        public static AppConfig Load()
        {
            Directory.CreateDirectory(Dir);
            AppConfig c = null;
            string[] candidates = new string[] {
                ConfigFile,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json")   // 구버전(PowerShell) 설정 가져오기
            };
            foreach (string p in candidates)
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    c = new JavaScriptSerializer().Deserialize<AppConfig>(File.ReadAllText(p, Encoding.UTF8));
                    if (c != null)
                    {
                        // 구버전에서 가져올 때는 체크 상태/옵션만 가져온다 (예전 방식으로 쌓인 잡음 항목은 버림)
                        if (p != ConfigFile) { c.catalog = new Dictionary<string, List<string>>(); Log.Write("구버전 설정을 가져왔습니다: " + p); }
                        break;
                    }
                }
                catch (Exception e) { Log.Write("설정 읽기 실패(" + p + "): " + e.Message); c = null; }
            }
            bool fresh = (c == null);
            if (c == null) c = CreateDefault();
            Normalize(c);
            if (fresh || !File.Exists(ConfigFile)) Save(c);
            return c;
        }

        /// <summary>구버전 이름/오타 정리, wanted ⊂ catalog 보장, 누락된 필드 채우기</summary>
        static void Normalize(AppConfig c)
        {
            if (c.hotkeys == null) c.hotkeys = new HotkeyCfg();
            if (c.overlay == null) c.overlay = new OverlayCfg();
            if (string.IsNullOrEmpty(c.hotkeys.scan)) c.hotkeys.scan = "F8";
            if (string.IsNullOrEmpty(c.hotkeys.auto)) c.hotkeys.auto = "F9";
            if (c.tickMs < 20) c.tickMs = 60;
            if (c.minPercent < 0) c.minPercent = 0;
            if (c.minPercent > 100) c.minPercent = 100;
            if (c.wanted == null) c.wanted = new Dictionary<string, List<string>>();
            if (c.catalog == null) c.catalog = new Dictionary<string, List<string>>();
            c.wanted = Clean(c.wanted);
            c.catalog = Clean(c.catalog);
            foreach (KeyValuePair<string, List<string>> kv in c.wanted) foreach (string m in kv.Value) c.AddToCatalog(kv.Key, m);
            AppConfig d = CreateDefault();                                     // 기본 목록의 항목은 항상 보이게
            foreach (KeyValuePair<string, List<string>> kv in d.catalog) foreach (string m in kv.Value) c.AddToCatalog(kv.Key, m);
        }

        static Dictionary<string, List<string>> Clean(Dictionary<string, List<string>> src)
        {
            Dictionary<string, List<string>> r = new Dictionary<string, List<string>>();
            foreach (KeyValuePair<string, List<string>> kv in src)
            {
                string w = kv.Key == "경기관" ? "기관총" : kv.Key;               // 구버전 이름
                List<string> l;
                if (!r.TryGetValue(w, out l)) { l = new List<string>(); r[w] = l; }
                foreach (string m0 in kv.Value ?? new List<string>())
                {
                    string m = m0.Replace("폴", "풀");
                    if (!l.Contains(m)) l.Add(m);
                }
            }
            return r;
        }

        public static void Save(AppConfig c)
        {
            lock (gate)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    string json = Pretty(new JavaScriptSerializer().Serialize(c));
                    string tmp = ConfigFile + ".tmp";
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    if (File.Exists(ConfigFile)) File.Delete(ConfigFile);
                    File.Move(tmp, ConfigFile);
                }
                catch (Exception e) { Log.Write("설정 저장 실패: " + e.Message); }
            }
        }

        // JavaScriptSerializer 는 한 줄로 출력하므로 사람이 읽기 쉽게 들여쓰기
        static string Pretty(string json)
        {
            StringBuilder sb = new StringBuilder();
            int indent = 0; bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr)
                {
                    sb.Append(ch);
                    if (ch == '\\' && i + 1 < json.Length) { sb.Append(json[++i]); }
                    else if (ch == '"') inStr = false;
                    continue;
                }
                switch (ch)
                {
                    case '"': inStr = true; sb.Append(ch); break;
                    case '{': case '[': sb.Append(ch); sb.Append('\n'); indent++; sb.Append(' ', indent * 2); break;
                    case '}': case ']': sb.Append('\n'); indent--; sb.Append(' ', indent * 2); sb.Append(ch); break;
                    case ',': sb.Append(ch); sb.Append('\n'); sb.Append(' ', indent * 2); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString().Replace("\n", Environment.NewLine);
        }
    }
}
