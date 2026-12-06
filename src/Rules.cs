using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace OnceHumanBlueprint
{
    /// <summary>게임 데이터(무기 이름, 수치 범위, 알려진 스타일). rules.json 으로 덮어쓸 수 있다.</summary>
    static class Rules
    {
        // {툴팁에 나오는 이름, 내부 무기 이름}. 앞쪽이 우선 (기관단총 > 기관총 > 소총 ...)
        public static readonly string[][] Weapons = new string[][] {
            new string[] { "기관단총", "기관단총" }, new string[] { "경기관총", "기관총" }, new string[] { "기관총", "기관총" },
            new string[] { "산탄총", "산탄총" }, new string[] { "저격총", "저격총" }, new string[] { "석궁", "석궁" },
            new string[] { "소총", "소총" }, new string[] { "권총", "권총" }
        };
        public const string WeaponAlt = "기관단총|경기관총|기관총|산탄총|저격총|석궁|소총|권총";

        // 수치 종류별 고정 범위 (이름이 깨져 읽혔을 때 범위로 종류를 추정)
        public static Dictionary<string, double[]> Ranges = new Dictionary<string, double[]>
        {
            { "대미지", new double[] { 34, 50 } }, { "크뎀", new double[] { 30, 40 } }, { "크리", new double[] { 12, 16 } },
            { "약점", new double[] { 18, 24 } }, { "원소", new double[] { 15, 20 } }
        };

        // 모듈 이름으로 인정하는 스타일. 목록에 없는 이름은 OCR 오인식일 수 있어 자동 추가하지 않는다.
        public static HashSet<string> KnownStyles = new HashSet<string>
        {
            "속사", "대형", "소형", "경량", "정밀", "안정", "돌격", "풀장전", "휴대용", "간편"
        };

        public static string Norm(string s)
        {
            return Regex.Replace(s ?? "", @"[\s·\.\,\:\;\-_]", "");
        }

        public static string WeaponOf(string normText)
        {
            foreach (string[] w in Weapons) if (normText.Contains(w[0])) return w[1];
            return null;
        }

        public static string KindByRange(double lo, double hi)
        {
            foreach (KeyValuePair<string, double[]> kv in Ranges)
                if (Math.Abs(kv.Value[0] - lo) < 0.001 && Math.Abs(kv.Value[1] - hi) < 0.001) return kv.Key;
            return "?";
        }

        /// <summary>rules.json: {"ranges":{"대미지":[34,50]}, "knownStyles":["속사",...]}  (없으면 기본값 사용)</summary>
        public static void LoadOverrides(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> root = js.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                if (root == null) return;
                object o;
                if (root.TryGetValue("ranges", out o))
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d != null) foreach (KeyValuePair<string, object> kv in d)
                    {
                        ArrayList a = kv.Value as ArrayList;
                        if (a != null && a.Count == 2) Ranges[kv.Key] = new double[] { Convert.ToDouble(a[0]), Convert.ToDouble(a[1]) };
                    }
                }
                if (root.TryGetValue("knownStyles", out o))
                {
                    ArrayList a = o as ArrayList;
                    if (a != null) foreach (object s in a) KnownStyles.Add(Convert.ToString(s));
                }
            }
            catch (Exception e) { Log.Write("rules.json 읽기 실패: " + e.Message); }
        }
    }
}
