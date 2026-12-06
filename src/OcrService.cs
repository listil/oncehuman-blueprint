using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;

namespace OnceHumanBlueprint
{
    /// <summary>
    /// Windows 내장 OCR(Windows.Media.Ocr). 이 PC 처럼 통합 Windows.winmd 가 없어도 빌드되도록
    /// WinRT 형식을 컴파일 시점이 아니라 실행 시점에 리플렉션/dynamic 으로 호출한다.
    /// </summary>
    sealed class OcrService
    {
        readonly object engine;
        readonly Type tEngine, tSb, tPf, tAm, tRes;
        readonly MethodInfo mCreateCopy, mRecognize, mAsBuffer, mAsTask;
        readonly int maxDim;
        readonly object gate = new object();

        static Type WT(string full, string asm)
        {
            return Type.GetType(full + ", " + asm + ", ContentType=WindowsRuntime");
        }

        public OcrService(string langTag)
        {
            tEngine = WT("Windows.Media.Ocr.OcrEngine", "Windows.Media.Ocr");
            Type tLang = WT("Windows.Globalization.Language", "Windows.Globalization");
            tSb = WT("Windows.Graphics.Imaging.SoftwareBitmap", "Windows.Graphics.Imaging");
            tPf = WT("Windows.Graphics.Imaging.BitmapPixelFormat", "Windows.Graphics.Imaging");
            tAm = WT("Windows.Graphics.Imaging.BitmapAlphaMode", "Windows.Graphics.Imaging");
            tRes = WT("Windows.Media.Ocr.OcrResult", "Windows.Media.Ocr");
            if (tEngine == null || tLang == null || tSb == null || tRes == null)
                throw new InvalidOperationException("이 Windows 에서는 내장 OCR 을 사용할 수 없습니다. (Windows 10 이상 필요)");

            object lang = Activator.CreateInstance(tLang, langTag);
            engine = tEngine.GetMethod("TryCreateFromLanguage").Invoke(null, new object[] { lang });
            if (engine == null)
                throw new InvalidOperationException("Windows 한국어 OCR 이 설치되어 있지 않습니다.\n설정 > 시간 및 언어 > 언어 및 지역 > 한국어 > 언어 옵션 > '광학 문자 인식(OCR)' 설치 후 다시 실행하세요.");

            mCreateCopy = FindMethod(tSb, "CreateCopyFromBuffer", 5);
            mRecognize = tEngine.GetMethod("RecognizeAsync");
            mAsBuffer = typeof(WindowsRuntimeBufferExtensions).GetMethod("AsBuffer", new Type[] { typeof(byte[]) });
            mAsTask = null;
            foreach (MethodInfo mi in typeof(WindowsRuntimeSystemExtensions).GetMethods())
            {
                if (mi.Name == "AsTask" && mi.IsGenericMethodDefinition && mi.GetParameters().Length == 1
                    && mi.GetParameters()[0].ParameterType.Name.StartsWith("IAsyncOperation`1")) { mAsTask = mi; break; }
            }
            object md = tEngine.GetProperty("MaxImageDimension").GetValue(null, null);
            maxDim = md is uint ? (int)(uint)md : 2600;
        }

        static MethodInfo FindMethod(Type t, string name, int paramCount)
        {
            foreach (MethodInfo m in t.GetMethods()) if (m.Name == name && m.GetParameters().Length == paramCount) return m;
            return null;
        }

        /// <summary>비트맵을 scale 배로 키워 OCR. 반환 좌표는 원본 비트맵 기준.</summary>
        public List<OcrLineInfo> Recognize(Bitmap src, double scale)
        {
            double sc = Math.Min(scale, (double)maxDim / Math.Max(src.Width, src.Height));   // OCR 최대 크기 제한
            int w = Math.Max(1, (int)(src.Width * sc)), h = Math.Max(1, (int)(src.Height * sc));
            using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(src, new Rectangle(0, 0, w, h));
                }
                BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] buf = new byte[d.Stride * h];
                Marshal.Copy(d.Scan0, buf, 0, buf.Length);
                b.UnlockBits(d);

                List<OcrLineInfo> outList = new List<OcrLineInfo>();
                lock (gate)
                {
                    object ibuf = mAsBuffer.Invoke(null, new object[] { buf });
                    object sb = mCreateCopy.Invoke(null, new object[] { ibuf, Enum.ToObject(tPf, 87), w, h, Enum.ToObject(tAm, 0) });   // Bgra8, Premultiplied
                    try
                    {
                        object op = mRecognize.Invoke(engine, new object[] { sb });
                        Task t = (Task)mAsTask.MakeGenericMethod(tRes).Invoke(null, new object[] { op });
                        t.Wait();
                        dynamic res = t.GetType().GetProperty("Result").GetValue(t, null);
                        foreach (dynamic line in res.Lines)
                        {
                            double top = double.MaxValue, bot = 0, left = double.MaxValue;
                            foreach (dynamic word in line.Words)
                            {
                                dynamic r = word.BoundingRect;
                                double x = (double)r.X, y = (double)r.Y, rh = (double)r.Height;
                                if (y < top) top = y;
                                if (y + rh > bot) bot = y + rh;
                                if (x < left) left = x;
                            }
                            outList.Add(new OcrLineInfo { Text = (string)line.Text, Top = top / sc, Left = left / sc, Height = (bot - top) / sc });
                        }
                    }
                    finally { IDisposable disp = sb as IDisposable; if (disp != null) disp.Dispose(); }
                }
                return outList;
            }
        }
    }
}
