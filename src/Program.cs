using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Quitar marca de agua IA")]
[assembly: System.Reflection.AssemblyProduct("WatermarkRemover")]
[assembly: System.Reflection.AssemblyDescription("Elimina la marca C2PA / Content Credentials de imágenes de ChatGPT")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace WatermarkRemover
{
    static class Program
    {
        [DllImport("kernel32.dll")]
        static extern bool AttachConsole(int pid);

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--cli" || args[0] == "/cli" || args[0] == "--help" || args[0] == "-h" || args[0] == "/?"))
                return RunCli(args);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args));
            return 0;
        }

        static int RunCli(string[] args)
        {
            AttachConsole(-1);
            Console.WriteLine();
            bool inPlace = false, keep = false, check = false;
            string outDir = null;
            var files = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--in-place" || a == "-i") inPlace = true;
                else if (a == "--keep-non-ai" || a == "-k") keep = true;
                else if (a == "--check" || a == "-c") check = true;
                else if ((a == "--out" || a == "-o") && i + 1 < args.Length) outDir = args[++i];
                else files.Add(a);
            }
            if (args[0] != "--cli" && args[0] != "/cli" || files.Count == 0)
            {
                Console.WriteLine("Uso: WatermarkRemover.exe --cli [opciones] <archivos o carpetas>...");
                Console.WriteLine("  -c, --check        Solo analizar, no modificar nada");
                Console.WriteLine("  -i, --in-place     Sobrescribir el original (guarda copia .bak)");
                Console.WriteLine("  -o, --out <dir>    Carpeta de salida (por defecto: nombre.sin-marca.ext)");
                Console.WriteLine("  -k, --keep-non-ai  Conservar la metadata que no sea de IA");
                Console.WriteLine("Sin --cli se abre la interfaz gráfica.");
                return 2;
            }
            int failures = 0, count = 0;
            foreach (string f in Processor.Expand(files))
            {
                count++;
                FileOutcome o = check ? Processor.Inspect(f) : Processor.Clean(f, inPlace, keep, outDir);
                Console.WriteLine((o.Ok ? "[OK]    " : "[FALLO] ") + f + " -> " + o.Message +
                    (o.OutputPath != null && !inPlace ? "  (" + o.OutputPath + ")" : ""));
                foreach (string s in o.Findings) Console.WriteLine("        * " + s);
                if (!o.Ok || (check && o.HadMarks)) failures++;
            }
            if (count == 0) Console.WriteLine("No se encontraron imágenes PNG/JPEG/WebP.");
            return failures > 0 ? 1 : 0;
        }
    }
}
