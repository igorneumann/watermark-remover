// Prueba automática: genera imágenes con un manifiesto C2PA falso (como el que
// incrusta ChatGPT), las limpia y comprueba que la marca desaparece y que los
// píxeles no cambian. Compilar con build-tests.ps1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using WatermarkRemover;

static class SelfTest
{
    static int failures;

    static void Check(bool cond, string msg)
    {
        Console.WriteLine((cond ? "  ok   " : "  FAIL ") + msg);
        if (!cond) failures++;
    }

    static byte[] Be32(uint v) { return new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }

    static uint Crc(byte[] b)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte x in b) { c ^= x; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320 : c >> 1; }
        return ~c;
    }

    static byte[] PngChunk(string type, byte[] payload)
    {
        var ms = new MemoryStream();
        ms.Write(Be32((uint)payload.Length), 0, 4);
        byte[] tp = Encoding.ASCII.GetBytes(type);
        var crcIn = new byte[4 + payload.Length];
        tp.CopyTo(crcIn, 0); payload.CopyTo(crcIn, 4);
        ms.Write(crcIn, 0, crcIn.Length);
        ms.Write(Be32(Crc(crcIn)), 0, 4);
        return ms.ToArray();
    }

    static byte[] FakeJumbf()
    {
        return Encoding.ASCII.GetBytes("\0\0\0\x40jumb\0\0\0\x1ejumdc2pa\0\x11\0\x10\x80\0\0\xaa\0\x38\x9b\x71\x03c2pa\0" +
            "c2pa.claim openai.com ChatGPT c2pa.actions digitalSourceType trainedAlgorithmicMedia");
    }

    static Bitmap TestBitmap()
    {
        var bmp = new Bitmap(64, 48, PixelFormat.Format24bppRgb);
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
                bmp.SetPixel(x, y, Color.FromArgb((x * 4) & 255, (y * 5) & 255, (x * y) & 255));
        return bmp;
    }

    static byte[] Encode(Bitmap b, ImageFormat f)
    {
        var ms = new MemoryStream(); b.Save(ms, f); return ms.ToArray();
    }

    static bool SamePixels(byte[] a, byte[] b)
    {
        using (var ba = new Bitmap(new MemoryStream(a)))
        using (var bb = new Bitmap(new MemoryStream(b)))
        {
            if (ba.Width != bb.Width || ba.Height != bb.Height) return false;
            for (int y = 0; y < ba.Height; y++)
                for (int x = 0; x < ba.Width; x++)
                    if (ba.GetPixel(x, y) != bb.GetPixel(x, y)) return false;
        }
        return true;
    }

    static byte[] Insert(byte[] d, int at, byte[] ins)
    {
        var r = new byte[d.Length + ins.Length];
        Buffer.BlockCopy(d, 0, r, 0, at);
        Buffer.BlockCopy(ins, 0, r, at, ins.Length);
        Buffer.BlockCopy(d, at, r, at + ins.Length, d.Length - at);
        return r;
    }

    static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "test-images";
        Directory.CreateDirectory(outDir);
        using (Bitmap bmp = TestBitmap())
        {
            // ---------------- PNG: caBX chunk (C2PA) + tEXt Software=ChatGPT
            Console.WriteLine("PNG");
            byte[] png = Encode(bmp, ImageFormat.Png);
            int afterIhdr = 8 + 25;
            byte[] marked = Insert(png, afterIhdr,
                Concat(PngChunk("caBX", FakeJumbf()), PngChunk("tEXt", Encoding.ASCII.GetBytes("Software\0ChatGPT"))));
            File.WriteAllBytes(Path.Combine(outDir, "chatgpt.png"), marked);
            CleanResult r = ImageCleaner.Clean(marked, true);
            Check(r.HasC2pa, "detecta C2PA");
            Check(!ImageCleaner.Clean(r.Output, false).HasAiMetadata, "salida sin marcas");
            Check(SamePixels(marked, r.Output), "pixeles identicos");
            Check(r.Findings.Exists(s => s.Contains("ChatGPT")), "detecta Software=ChatGPT");

            // ---------------- JPEG: APP11 JUMBF + APP2 ICC kept
            Console.WriteLine("JPEG");
            byte[] jpg = Encode(bmp, ImageFormat.Jpeg);
            byte[] jumbf = Concat(Encoding.ASCII.GetBytes("JP\0\x01\0\0\0\x01"), FakeJumbf());
            byte[] app11 = Concat(new byte[] { 0xFF, 0xEB, (byte)((jumbf.Length + 2) >> 8), (byte)(jumbf.Length + 2) }, jumbf);
            byte[] iccPayload = Concat(Encoding.ASCII.GetBytes("ICC_PROFILE\0\x01\x01"), new byte[40]);
            byte[] app2 = Concat(new byte[] { 0xFF, 0xE2, 0, (byte)(iccPayload.Length + 2) }, iccPayload);
            byte[] jmarked = Insert(jpg, 2, Concat(app2, app11));
            File.WriteAllBytes(Path.Combine(outDir, "chatgpt.jpg"), jmarked);
            r = ImageCleaner.Clean(jmarked, true);
            Check(r.HasC2pa, "detecta C2PA (APP11)");
            Check(!ImageCleaner.Clean(r.Output, false).HasAiMetadata, "salida sin marcas");
            Check(SamePixels(jmarked, r.Output), "pixeles identicos (sin recomprimir)");
            Check(Encoding.ASCII.GetString(r.Output).Contains("ICC_PROFILE"), "conserva perfil ICC");
        }

        // ---------------- WebP: VP8X + VP8L 1x1 + C2PA + XMP
        Console.WriteLine("WebP");
        byte[] vp8l = { 0x2f, 0, 0, 0, 0x10, 0x07, 0x10, 0x11, 0x11, 0x88, 0x88, 0xfe, 0x07, 0 };
        byte[] vp8x = { 0x04, 0, 0, 0, 0, 0, 0, 0, 0, 0 }; // XMP flag, 1x1
        byte[] xmp = Encoding.ASCII.GetBytes("<x:xmpmeta><Iptc4xmpExt:DigitalSourceType>trainedAlgorithmicMedia</Iptc4xmpExt:DigitalSourceType></x:xmpmeta>");
        byte[] body = Concat(Encoding.ASCII.GetBytes("WEBP"),
            Concat(RiffChunk("VP8X", vp8x), Concat(RiffChunk("VP8L", vp8l), Concat(RiffChunk("XMP ", xmp), RiffChunk("C2PA", FakeJumbf())))));
        byte[] webp = Concat(Encoding.ASCII.GetBytes("RIFF"), Concat(Le32((uint)body.Length), body));
        File.WriteAllBytes(Path.Combine(outDir, "chatgpt.webp"), webp);
        CleanResult w = ImageCleaner.Clean(webp, true);
        Check(w.HasC2pa, "detecta C2PA");
        Check(!ImageCleaner.Clean(w.Output, false).HasAiMetadata, "salida sin marcas");
        Check(w.Output[20 + 8] == 0, "flag XMP de VP8X apagado");
        Check(BitConverter.ToUInt32(w.Output, 4) + 8 == w.Output.Length, "tamano RIFF correcto");
        Check(Encoding.ASCII.GetString(w.Output).Contains("VP8L"), "conserva imagen VP8L");

        // ---------------- clean image stays untouched
        Console.WriteLine("Imagen sin marca");
        using (Bitmap bmp = TestBitmap())
        {
            byte[] png = Encode(bmp, ImageFormat.Png);
            CleanResult c = ImageCleaner.Clean(png, false);
            Check(!c.HasAiMetadata && !c.Changed, "no se modifica ni da falso positivo");
        }

        Console.WriteLine(failures == 0 ? "\nTODO OK" : "\n" + failures + " FALLO(S)");
        return failures == 0 ? 0 : 1;
    }

    static byte[] Le32(uint v) { return new[] { (byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24) }; }

    static byte[] RiffChunk(string fourcc, byte[] p)
    {
        byte[] r = Concat(Encoding.ASCII.GetBytes(fourcc), Concat(Le32((uint)p.Length), p));
        return (p.Length & 1) == 1 ? Concat(r, new byte[1]) : r;
    }

    static byte[] Concat(byte[] a, byte[] b)
    {
        var r = new byte[a.Length + b.Length];
        a.CopyTo(r, 0); b.CopyTo(r, a.Length);
        return r;
    }
}
