using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using JinTie;

// Phase A local baseline: real Keys + Vault + Wire.Wrap only.
// Synthetic data in a brand-new directory supplied by the regression script.
// No clipboard API, no network, no UI. Does not print payload contents.
static class VaultRegression {
    const int Rounds = 3;
    static int passed, failed;

    static void Check(bool condition, string name) {
        if (condition) { passed++; Console.WriteLine("PASS " + name); }
        else { failed++; Console.WriteLine("FAIL " + name); }
    }

    static bool Contains(byte[] data, byte[] pattern) {
        if (pattern.Length == 0 || data.Length < pattern.Length) return false;
        for (int i = 0; i <= data.Length - pattern.Length; i++) {
            bool same = true;
            for (int j = 0; j < pattern.Length; j++) {
                if (data[i + j] != pattern[j]) { same = false; break; }
            }
            if (same) return true;
        }
        return false;
    }

    static byte[] MakeTransparentPng(int round) {
        using (var bmp = new Bitmap(72, 58, PixelFormat.Format32bppArgb))
        using (var ms = new MemoryStream()) {
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                    bmp.SetPixel(x, y, Color.FromArgb(0, 0, 0, 0));
            for (int y = 10; y < 26; y++)
                for (int x = 12; x < 34; x++)
                    bmp.SetPixel(x, y, Color.FromArgb(255, 80, 90, 120));
            bmp.SetPixel(48, 40, Color.FromArgb(96, (round * 37) % 200 + 20, 40, 200));
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    static void CheckTransparentPng(string wrapped, string name) {
        Check(Wire.Picture(wrapped), name + ".picture-flag");
        byte[] png = Convert.FromBase64String(wrapped.Substring(1));
        using (var ms = new MemoryStream(png))
        using (var bmp = new Bitmap(ms)) {
            bool ok = bmp.Width == 72 && bmp.Height == 58 &&
                bmp.GetPixel(0, 0).A == 0 &&
                bmp.GetPixel(12, 10).ToArgb() == Color.FromArgb(255, 80, 90, 120).ToArgb() &&
                bmp.GetPixel(48, 40).A == 96;
            Check(ok, name + ".transparent-pixels-preserved");
        }
    }

    static string StoreVerify(Keys keys, Dictionary<string, string> expected, string text, bool incoming, string name) {
        int before = Vault.Files(keys).Length;
        string path = Vault.Store(keys, text, incoming);
        Check(File.Exists(path), name + ".file-created");
        Check(Vault.Files(keys).Length == before + 1, name + ".history-count-plus-one");
        string back = null;
        try { back = Vault.Read(path); } catch (Exception) { back = null; }
        Check(back == text, name + ".readback-equal");
        byte[] raw = File.ReadAllBytes(path);
        if (Wire.Picture(text)) {
            byte[] signature = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            Check(!Contains(raw, signature), name + ".ciphertext-has-no-png-plaintext");
        } else {
            Check(!Contains(raw, Encoding.UTF8.GetBytes(text)), name + ".ciphertext-has-no-text-plaintext");
        }
        expected[path] = text;
        return path;
    }

    static bool AllReadable(Dictionary<string, string> expected) {
        foreach (var kv in expected) {
            try { if (Vault.Read(kv.Key) != kv.Value) return false; }
            catch (Exception) { return false; }
        }
        return true;
    }

    [STAThread]
    static int Main(string[] args) {
        if (args.Length != 1) { Console.WriteLine("usage: VaultRegression <fresh-empty-dir>"); return 2; }
        string root = Path.GetFullPath(args[0]);
        if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Length != 0) {
            Console.WriteLine("FAIL target-dir-not-fresh");
            return 2;
        }
        Directory.CreateDirectory(root);
        string vaultDir = Path.Combine(root, "vault");
        var expected = new Dictionary<string, string>();
        int duplicateOps = 0, tamperRejected = 0, deletedEntries = 0, pngRounds = 0, rebuilds = 0;

        try {
            Keys keys = new Keys(vaultDir);
            Check(File.Exists(Path.Combine(vaultDir, "identity.bin")), "keys.identity-created");
            Check(keys.Cert != null && keys.Cert.HasPrivateKey, "keys.cert-has-private-key");
            Check(keys.Secret == null && keys.Peers.Length == 0, "keys.initial-unpaired");
            byte[] identity = keys.Cert.RawData;
            byte[] pin = keys.Pin;

            for (int round = 1; round <= Rounds; round++) {
                string rp = "r" + round;

                string zh = "第" + round + "轮 中文剪贴板同步测试，仅用于隔离回归。";
                string emoji = "emoji " + round + " 😀🚀🧪✅";
                string multi = "第" + round + "轮第一行\n第二行\tTab\r\n第三行 🙂";
                string dup = "重复复制 第" + round + "轮 ✅\n同一内容两次操作";

                string zhPath = StoreVerify(keys, expected, zh, false, rp + ".zh");
                StoreVerify(keys, expected, emoji, false, rp + ".emoji");
                StoreVerify(keys, expected, multi, true, rp + ".multiline");

                byte[] png = MakeTransparentPng(round);
                string pngText = Wire.Wrap(png);
                CheckTransparentPng(pngText, rp + ".png.source");
                string pngPath = StoreVerify(keys, expected, pngText, true, rp + ".png");
                CheckTransparentPng(Vault.Read(pngPath), rp + ".png.stored-readback");
                pngRounds++;

                int dupBefore = Vault.Files(keys).Length;
                string dup1 = StoreVerify(keys, expected, dup, false, rp + ".duplicate.first");
                string dup2 = StoreVerify(keys, expected, dup, false, rp + ".duplicate.second");
                Check(dup1 != dup2 && File.Exists(dup1) && File.Exists(dup2), rp + ".duplicate.two-independent-entries");
                Check(Vault.Files(keys).Length == dupBefore + 2, rp + ".duplicate.history-count-plus-two");
                duplicateOps += 2;

                Keys rebuilt = new Keys(vaultDir);
                rebuilds++;
                Check(rebuilt.Cert.RawData.SequenceEqual(identity) && Keys.Same(rebuilt.Pin, pin), rp + ".rebuild.identity-stable");
                Check(Vault.Files(rebuilt).Length == expected.Count, rp + ".rebuild.history-count");
                Check(AllReadable(expected), rp + ".rebuild.readback-all-" + expected.Count + "-entries");

                string tamperText = "篡改检测 第" + round + "轮 合成密文完整性";
                string tamperPath = Vault.Store(keys, tamperText, false);
                byte[] blob = File.ReadAllBytes(tamperPath);
                int at = blob.Length / 2;
                blob[at] ^= 0x5A;
                File.WriteAllBytes(tamperPath, blob);
                Exception rejected = null;
                try { string ignored = Vault.Read(tamperPath); } catch (Exception ex) { rejected = ex; }
                Check(rejected != null, rp + ".tamper.rejected");
                if (rejected != null) tamperRejected++;
                File.Delete(tamperPath);
                Check(!File.Exists(tamperPath), rp + ".tamper.own-file-removed");
                Check(Vault.Files(keys).Length == expected.Count, rp + ".tamper.history-count-restored");

                File.Delete(zhPath);
                expected.Remove(zhPath);
                deletedEntries++;
                Check(!File.Exists(zhPath), rp + ".delete.one-removed");
                Check(Vault.Files(keys).Length == expected.Count, rp + ".delete.history-count-minus-one");
                Check(AllReadable(expected), rp + ".delete.others-still-readable-" + expected.Count);
            }

            Keys finalKeys = new Keys(vaultDir);
            rebuilds++;
            Check(finalKeys.Cert.RawData.SequenceEqual(identity) && Keys.Same(finalKeys.Pin, pin), "final.rebuilt.identity-stable");
            Check(Vault.Files(finalKeys).Length == expected.Count, "final.history-count-matches");
            Check(expected.Count == Rounds * 5, "final.expected-survivor-count");
            Check(AllReadable(expected), "final.rebuild.readback-all-" + expected.Count + "-entries");
            Check(duplicateOps == Rounds * 2, "final.duplicate-operations-count");
            Check(tamperRejected == Rounds, "final.tamper-rejected-count");
            Check(deletedEntries == Rounds, "final.deleted-entry-count");
            Check(pngRounds == Rounds, "final.png-round-count");
            Check(rebuilds == Rounds + 1, "final.keys-rebuild-count");
        } catch (Exception ex) {
            failed++;
            Console.WriteLine("FAIL unexpected." + ex.GetType().Name);
        }

        Console.WriteLine("SUMMARY rounds=" + Rounds + " assertions=" + (passed + failed) +
            " passed=" + passed + " failed=" + failed + " duplicate_ops=" + duplicateOps +
            " tamper_rejected=" + tamperRejected + " deleted=" + deletedEntries +
            " png_rounds=" + pngRounds + " rebuilds=" + rebuilds + " history_remaining=" + expected.Count);
        return failed == 0 ? 0 : 1;
    }
}
