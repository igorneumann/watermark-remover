using System;
using System.Collections.Generic;
using System.IO;

namespace WatermarkRemover
{
    public class FileOutcome
    {
        public string Path;
        public string OutputPath;
        public string Format = "";
        public bool Ok;
        public bool HadMarks;
        public bool Residual;
        public string Message = "";
        public List<string> Findings = new List<string>();
        public List<string> Actions = new List<string>();
    }

    public static class Processor
    {
        public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".jfif", ".webp" };

        public static bool IsSupported(string path)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (Array.IndexOf(Extensions, ext) < 0) return false;
            return !path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase);
        }

        public static IEnumerable<string> Expand(IEnumerable<string> inputs)
        {
            foreach (string p in inputs)
            {
                if (Directory.Exists(p))
                {
                    foreach (string f in Directory.GetFiles(p, "*.*", SearchOption.AllDirectories))
                        if (IsSupported(f) && !IsCleanedName(f)) yield return f;
                }
                else if (File.Exists(p))
                {
                    yield return p;
                }
            }
        }

        static bool IsCleanedName(string f)
        {
            return System.IO.Path.GetFileNameWithoutExtension(f).EndsWith(".sin-marca", StringComparison.OrdinalIgnoreCase);
        }

        public static string CleanedPath(string path)
        {
            string dir = System.IO.Path.GetDirectoryName(path);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            string ext = System.IO.Path.GetExtension(path);
            return System.IO.Path.Combine(dir, name + ".sin-marca" + ext);
        }

        public static FileOutcome Inspect(string path)
        {
            var o = new FileOutcome { Path = path };
            try
            {
                byte[] data = File.ReadAllBytes(path);
                CleanResult r = ImageCleaner.Clean(data, false);
                o.Format = r.Format.ToUpperInvariant();
                o.HadMarks = r.HasC2pa || r.HasAiMetadata;
                o.Findings = r.Findings;
                o.Ok = true;
                o.Message = r.HasC2pa ? "Marca C2PA detectada"
                          : r.HasAiMetadata ? "Metadata IA detectada"
                          : "Sin marcas detectadas";
            }
            catch (Exception ex)
            {
                o.Ok = false;
                o.Format = ImageCleaner.DetectFormat(SafeHead(path)).ToUpperInvariant();
                o.Message = ex.Message;
            }
            return o;
        }

        static byte[] SafeHead(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                {
                    byte[] b = new byte[Math.Min(64, (int)fs.Length)];
                    fs.Read(b, 0, b.Length);
                    return b;
                }
            }
            catch { return new byte[0]; }
        }

        public static FileOutcome Clean(string path, bool inPlace, bool keepNonAi, string outputDir)
        {
            var o = new FileOutcome { Path = path };
            try
            {
                byte[] data = File.ReadAllBytes(path);
                CleanResult r = ImageCleaner.Clean(data, !keepNonAi);
                o.Format = r.Format.ToUpperInvariant();
                o.HadMarks = r.HasC2pa || r.HasAiMetadata;
                o.Findings = r.Findings;
                o.Actions = r.Actions;

                // Verify the result is really clean.
                CleanResult check = ImageCleaner.Clean(r.Output, false);
                o.Residual = check.HasC2pa || check.HasAiMetadata;

                string dest;
                if (inPlace)
                {
                    dest = path;
                    string bak = path + ".bak";
                    if (r.Changed && !File.Exists(bak)) File.Copy(path, bak);
                }
                else if (!string.IsNullOrEmpty(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                    dest = System.IO.Path.Combine(outputDir, System.IO.Path.GetFileName(path));
                    if (string.Equals(System.IO.Path.GetFullPath(dest), System.IO.Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                        dest = CleanedPath(path);
                }
                else
                {
                    dest = CleanedPath(path);
                }

                if (!inPlace || r.Changed) SafeWrite(dest, r.Output);
                o.OutputPath = dest;
                o.Ok = !o.Residual;
                long saved = data.Length - r.Output.Length;
                if (o.Residual) o.Message = "Atención: podrían quedar restos de marcas";
                else if (o.HadMarks) o.Message = "Marca eliminada (" + FormatBytes(saved) + " menos)";
                else if (r.Changed) o.Message = "Metadata eliminada (" + FormatBytes(saved) + " menos)";
                else o.Message = "Ya estaba limpia";
            }
            catch (Exception ex)
            {
                o.Ok = false;
                o.Message = "Error: " + ex.Message;
            }
            return o;
        }

        static void SafeWrite(string dest, byte[] bytes)
        {
            string tmp = dest + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(dest))
            {
                File.Replace(tmp, dest, null);
            }
            else
            {
                File.Move(tmp, dest);
            }
        }

        public static string FormatBytes(long b)
        {
            if (b < 0) b = 0;
            if (b < 1024) return b + " B";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#") + " KB";
            return (b / (1024.0 * 1024.0)).ToString("0.##") + " MB";
        }
    }
}
