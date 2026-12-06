using System;
using System.IO;
using System.Text;

namespace OnceHumanBlueprint
{
    /// <summary>화면 로그 + 파일 로그(크기 제한). 개인정보가 될 수 있는 화면 캡처는 저장하지 않는다.</summary>
    static class Log
    {
        static readonly object gate = new object();
        public static event Action<string> Line;
        public static string FilePath;
        const long MaxBytes = 512 * 1024;

        public static void Write(string msg)
        {
            string line = string.Format("[{0:HH:mm:ss.fff}] {1}", DateTime.Now, msg);
            lock (gate)
            {
                try
                {
                    if (FilePath != null)
                    {
                        FileInfo fi = new FileInfo(FilePath);
                        if (fi.Exists && fi.Length > MaxBytes)
                        {
                            string old = FilePath + ".1";
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(FilePath, old);
                        }
                        File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
                    }
                }
                catch { }
            }
            Action<string> h = Line;
            if (h != null) h(line);
        }
    }
}
