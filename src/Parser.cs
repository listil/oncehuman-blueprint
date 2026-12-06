using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace OnceHumanBlueprint
{
    public class OcrLineInfo { public string Text; public double Top, Left, Height; }
    public class Anchor { public double Left, Top, Height; }
    public class Stat { public string Kind; public double Value, Lo, Hi; public int Pct; }

    public class Judgement
    {
        public bool Valid;
        public string Status = "unsure";            // need | skip | unsure
        public string Weapon, Style, Style2, Effect;
        public List<Stat> Stats = new List<Stat>();
        public string Reason = "";
        public string Title = "";
        public bool Unknown;                        // 목록에 없는 새 모듈
        public string Raw = "";
        public string Module { get { return Style + "(" + Effect + ")"; } }
    }

    /// <summary>OCR 줄 목록 -> 설계도 정보/판정. (화면/OCR 에 의존하지 않는 순수 로직)</summary>
    static class Parser
    {
        static readonly Regex StyleInTitle = new Regex(@"(속사|대형|소형|경량|정밀|안정|돌격|[풀폴]장전|휴대용|간편)");
        static readonly Regex StatRe = new Regex(
            @"(?<v>\d+(?:[\.,]\d+)?)\s*%?\s*[\[\(\{【［I|l]?\s*(?<lo>\d+(?:[\.,]\d+)?)\s*%?\s*[-~–—]\s*(?<hi>\d+(?:[\.,]\d+)?)\s*%?");
        static readonly Regex ValueOnlyRe = new Regex(@"(?<v>\d{1,2}[\.,]\d)\s*%");
        static readonly Regex TitleModRe = new Regex(@"설계도[^가-힣]*(?<m>[가-힣]{1,6}?)(" + Rules.WeaponAlt + "|기관단|산탄|저격)");

        static double D(string s) { return double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture); }

        public static OcrLineInfo FindTitleLine(IList<OcrLineInfo> lines)
        {
            foreach (OcrLineInfo l in lines)
            {
                string n = Rules.Norm(l.Text);
                if (n.Length >= 7 && n.Contains("설계도"))
                {
                    foreach (string[] w in Rules.Weapons) if (n.Contains(w[0])) return l;
                    if (StyleInTitle.IsMatch(n)) return l;
                }
            }
            return null;
        }

        /// <summary>툴팁 위치 기준점. 제목이 깨져 읽혀도 다른 줄로 위치를 역산한다.</summary>
        public static Anchor FindAnchor(IList<OcrLineInfo> lines)
        {
            OcrLineInfo t = FindTitleLine(lines);
            if (t != null) return new Anchor { Left = t.Left, Top = t.Top, Height = t.Height };
            foreach (OcrLineInfo l in lines)   // 제목 아래 "튜닝 설계도" 부제
                if (Regex.IsMatch(Rules.Norm(l.Text), @"^[^가-힣]{0,3}튜닝설계도$"))
                    return new Anchor { Left = l.Left, Top = l.Top - 1.7 * l.Height, Height = l.Height * 1.6 };
            foreach (OcrLineInfo l in lines)   // "튜닝 속성"
                if (Rules.Norm(l.Text).Contains("튜닝속성"))
                    return new Anchor { Left = l.Left, Top = l.Top - 100, Height = l.Height };
            foreach (OcrLineInfo l in lines)   // "[… 스타일]"
                if (Regex.IsMatch(Rules.Norm(l.Text), @"^\[?[가-힣]{1,6}스타일\]?$"))
                    return new Anchor { Left = l.Left, Top = l.Top - 9.6 * l.Height, Height = l.Height * 1.6 };
            return null;
        }

        static string Kind(string n)
        {
            if (Regex.IsMatch(n, "크리|티컬|크"))
                return (Regex.IsMatch(n, "대미지|미지") && !Regex.IsMatch(n, "확|률")) ? "크뎀" : "크리";   // 크리티컬 확률 vs 대미지
            if (n.Contains("약")) return "약점";
            if (Regex.IsMatch(n, "원소|원")) return "원소";
            if (Regex.IsMatch(n, "대미지|무기|미지")) return "대미지";
            return "?";
        }

        public static Judgement Judge(IList<OcrLineInfo> lines, AppConfig cfg)
        {
            Judgement r = new Judgement();
            OcrLineInfo title = FindTitleLine(lines);
            if (title != null) r.Title = title.Text;
            r.Raw = string.Join("\n", lines.Select(l => l.Text).ToArray());

            // 무기 종류: 제목 -> "~에 적용됩니다"(총기) / "활과 석궁에 사용 가능합니다"(석궁)
            List<string> src = new List<string>();
            if (title != null) src.Add(Rules.Norm(title.Text));
            // 툴팁이 화면 오른쪽 끝에서 잘리면 "적용됩니다" 가 "적&" 처럼 깨지므로 "시리즈 ~총" 줄도 근거로 쓴다
            foreach (OcrLineInfo l in lines) if (Regex.IsMatch(l.Text, @"적용|사용\s*가능|시리즈|에\s*적")) src.Add(Rules.Norm(l.Text));
            foreach (string s in src) { r.Weapon = Rules.WeaponOf(s); if (r.Weapon != null) break; }
            if (r.Weapon == null && title != null)       // 제목에 "휴대용 저격" 처럼 줄여 쓰인 경우
            {
                string tn = Rules.Norm(title.Text);
                foreach (string[] sw in new string[][] { new string[] { "기관단", "기관단총" }, new string[] { "산탄", "산탄총" }, new string[] { "저격", "저격총" } })
                    if (tn.Contains(sw[0])) { r.Weapon = sw[1]; break; }
            }

            // 모듈 이름: 제목의 수식어("휴대용 석궁" -> 휴대용)를 우선, [간편 스타일] 줄은 보조
            string bracket = null, tmod = null;
            foreach (OcrLineInfo l in lines)
            {
                Match m = Regex.Match(Rules.Norm(l.Text), @"([가-힣]{1,6})스타일");
                if (m.Success) { bracket = m.Groups[1].Value.Replace("폴", "풀"); break; }
            }
            if (title != null)
            {
                Match m = TitleModRe.Match(Rules.Norm(title.Text));
                if (m.Success) tmod = m.Groups["m"].Value.Replace("폴", "풀");
            }
            r.Style2 = bracket;
            if (tmod != null && Rules.KnownStyles.Contains(tmod)) r.Style = tmod;
            else if (bracket != null && Rules.KnownStyles.Contains(bracket)) r.Style = bracket;
            else if (tmod != null && tmod == bracket) r.Style = tmod;      // 새 스타일은 두 곳에서 같게 읽힐 때만 인정

            // 제목의 수식어를 못 읽었는데(툴팁 제목이 화면 밖으로 잘림 등) 대괄호가 '간편' 이면, 실제 모듈은 제목의 다른 이름(예: 휴대용)일 수 있다.
            // '간편' 은 필요 목록에 넣는 이름이 아니므로 그대로 확정하면 필요한 모듈을 '불필요' 로 놓친다 -> 확정하지 않는다.
            bool titleModMissing = false;
            if (bracket == "간편" && (tmod == null || !Rules.KnownStyles.Contains(tmod))) { r.Style = null; titleModMissing = true; }

            // 수치 줄: 값 [최소-최대]
            List<Stat> stats = new List<Stat>();
            for (int li = 0; li < lines.Count; li++)
            {
                string txt = lines[li].Text;
                txt = Regex.Replace(txt, @"(\d)0/0(?=[\[\(\-\]\)\s,]|$)", "$1%");           // '%' 를 '0/0' 으로 읽은 경우 (18.9% -> 18.90/0)
                txt = Regex.Replace(txt, @"(\d)96(?=[\[\(\-\]\)\s,]|$)", "$1%");            // '%' 를 '96' 으로 읽은 경우
                txt = Regex.Replace(txt, @"(?<=[\d\.\+\[\-])[Oo]", "0");                    // 숫자 0 을 알파벳 O 로 읽은 경우
                txt = Regex.Replace(txt, @"[Oo](?=[\d\.%])", "0");
                double v, lo, hi;
                Match m = StatRe.Match(txt);
                if (m.Success)
                {
                    v = D(m.Groups["v"].Value); lo = D(m.Groups["lo"].Value); hi = D(m.Groups["hi"].Value);
                }
                else
                {   // 범위 표시가 깨졌을 때: 값만 읽고 알려진 범위 표로 검증
                    Match m2 = ValueOnlyRe.Match(txt);
                    if (!m2.Success) continue;
                    string kk = Kind(Rules.Norm(txt));
                    if (kk == "?" && li > 0 && !StatRe.IsMatch(lines[li - 1].Text)) kk = Kind(Rules.Norm(lines[li - 1].Text));
                    double[] rg;
                    if (!Rules.Ranges.TryGetValue(kk, out rg)) continue;
                    v = D(m2.Groups["v"].Value); lo = rg[0]; hi = rg[1];
                }
                if (v > hi && v / 10 >= lo && v / 10 <= hi) v = v / 10;                       // 소수점 누락 보정
                if (lo >= hi || v < lo || v > hi) continue;                                    // 범위 불일치 = 오인식
                string kind = Kind(Rules.Norm(lines[li].Text));
                if (kind == "?" && li > 0 && !StatRe.IsMatch(lines[li - 1].Text))            // 이름이 윗줄로 넘어간 경우
                    kind = Kind(Rules.Norm(lines[li - 1].Text));
                if (kind == "?") kind = Rules.KindByRange(lo, hi);
                stats.Add(new Stat { Kind = kind, Value = v, Lo = lo, Hi = hi, Pct = (int)Math.Round((v - lo) / (hi - lo) * 100, MidpointRounding.AwayFromZero) });
            }
            // 여러 OCR 패스의 줄이 합쳐져 들어오므로 같은 종류는 먼저 유효하게 읽힌 것 하나만 사용
            List<Stat> uniq = new List<Stat>();
            foreach (Stat s in stats) if (!uniq.Any(u => u.Kind == s.Kind)) uniq.Add(s);
            r.Stats = uniq;
            Stat eff = uniq.FirstOrDefault(s => s.Kind != "대미지");
            if (eff != null) r.Effect = eff.Kind;

            if (r.Weapon == null) { r.Reason = "무기 종류 판독 실패"; return r; }
            if (r.Style == null)
            {
                r.Reason = titleModMissing ? "모듈 이름(제목) 판독 실패 - 툴팁 제목이 화면 밖으로 잘렸는지 확인하고 다시 스캔" : "스타일 판독 실패";
                return r;
            }
            if (uniq.Count < 2 || r.Effect == null || r.Effect == "?") { r.Reason = "수치 판독 실패"; return r; }
            r.Valid = true;

            if (!cfg.InCatalog(r.Weapon, r.Module)) r.Unknown = true;
            if (!cfg.IsWanted(r.Weapon, r.Module))
            {
                r.Status = "skip";
                r.Reason = r.Unknown ? "새로 발견된 모듈 - 설정에서 체크하면 필요로 판정" : "필요 목록에 없는 모듈";
                return r;
            }
            if (uniq.Any(s => s.Pct < cfg.minPercent)) { r.Status = "skip"; r.Reason = "수치 낮음 (기준 " + cfg.minPercent + "%)"; return r; }
            r.Status = "need"; r.Reason = "필요 모듈 + 수치 충족";
            return r;
        }

        public static string Format(Judgement r)
        {
            string mod = r.Style != null ? string.Format("{0} {1}({2})", r.Weapon, r.Style, r.Effect) : "?";
            if (r.Style2 != null && r.Style != null && r.Style2 != r.Style) mod += " [" + r.Style2 + " 스타일]";
            string st = string.Join("  |  ", r.Stats.Select(s => string.Format("{0} {1} [{2}-{3}] {4}%", s.Kind, s.Value, s.Lo, s.Hi, s.Pct)).ToArray());
            string tag = r.Status == "need" ? "필요" : r.Status == "skip" ? "불필요" : "판독불가";
            return tag + "  " + mod + "\n" + st + "\n" + r.Reason;
        }
    }
}
