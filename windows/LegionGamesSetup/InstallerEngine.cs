using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace LegionGamesSetup
{
    internal sealed class InstallerResult
    {
        public string MoonlightVersion;
        public string NetBirdVersion;
        public string MoonlightExe;
    }

    internal sealed class InstallerEngine
    {
        private const string MoonlightManifestUrl =
            "https://pkgs.legiongames.ru/moonlight/latest/manifest.json";
        private const string NetBirdManifestUrl =
            "https://pkgs.legiongames.ru/netbird/latest/manifest.json";

        private readonly Action<int, string> _report;
        private readonly string _tempDir;
        private readonly string _logPath;

        public InstallerEngine(Action<int, string> report)
        {
            _report = report;
            _tempDir = Path.Combine(Path.GetTempPath(),
                "LegionGamesSetup-" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
            _logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LegionGames", "install.log");
        }

        private void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logPath));
                File.AppendAllText(_logPath,
                    DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + " " + message + "\r\n",
                    Encoding.UTF8);
            }
            catch
            {
                // logging must never fail installation
            }
        }

        private void Progress(int percent, string text)
        {
            if (_report != null)
            {
                _report(percent, text);
            }
        }

        public InstallerResult Run()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                Directory.CreateDirectory(_tempDir);
                Log("Installer started");

                Progress(2, "Получение списка установщиков...");
                string moonlightRaw = DownloadText(MoonlightManifestUrl);
                string netbirdRaw = DownloadText(NetBirdManifestUrl);

                Progress(8, "Проверка подписи Moonlight...");
                Dictionary<string, object> moonlight = ParseObject(moonlightRaw);
                VerifyMoonlightManifest(moonlight);

                Dictionary<string, object> netbird = ParseObject(netbirdRaw);
                string versionMoonlight = GetString(moonlight, "version");
                string versionNetBird = GetString(netbird, "version");

                bool arm64 = IsArm64();
                Dictionary<string, object> moonlightAsset = GetAsset(moonlight, "windows");
                string netbirdKey = arm64 ? "windows_arm64_installer_exe" : "windows_x64_installer_exe";
                Dictionary<string, object> netbirdAsset = GetAsset(netbird, netbirdKey);

                string moonlightFile = Path.Combine(_tempDir, "MoonlightSetup.exe");
                string netbirdFile = Path.Combine(_tempDir, arm64 ? "netbird-arm64-setup.exe" : "netbird-x64-setup.exe");

                long totalBytes = GetSize(moonlightAsset) + GetSize(netbirdAsset);
                long doneBytes = 0;
                Progress(12, "Загрузка NetBird " + versionNetBird + "...");
                DownloadFile(GetUrl(netbirdAsset), netbirdFile, GetHash(netbirdAsset), GetSize(netbirdAsset),
                    delegate (long current, long contentLength)
                    {
                        doneBytes = current;
                        Progress(12 + (int)Math.Min(23, 23 * doneBytes / Math.Max(1, totalBytes)),
                            "Загрузка NetBird " + versionNetBird + "...");
                    });
                doneBytes = GetSize(netbirdAsset);

                Progress(36, "Загрузка Moonlight " + versionMoonlight + "...");
                DownloadFile(GetUrl(moonlightAsset), moonlightFile, GetHash(moonlightAsset), GetSize(moonlightAsset),
                    delegate (long current, long contentLength)
                    {
                        long soFar = doneBytes + current;
                        Progress(36 + (int)Math.Min(24, 24 * soFar / Math.Max(1, totalBytes)),
                            "Загрузка Moonlight " + versionMoonlight + "...");
                    });

                Progress(58, "Установка NetBird...");
                Log("Installing NetBird");
                int rc = RunInstaller(netbirdFile, "/S", "NetBird");
                if (rc != 0)
                {
                    throw new InvalidOperationException("NetBird installer failed with exit code " + rc);
                }

                Progress(76, "Установка Moonlight...");
                Log("Installing Moonlight");
                rc = RunInstaller(moonlightFile, "/quiet /norestart", "Moonlight");
                if (rc != 0)
                {
                    throw new InvalidOperationException("Moonlight installer failed with exit code " + rc);
                }

                Progress(96, "Проверка установки...");
                string moonlightExe = FindMoonlight();
                Log("Moonlight executable: " + (moonlightExe ?? "<not found>"));
                Progress(100, "Готово");

                InstallerResult result = new InstallerResult();
                result.MoonlightVersion = versionMoonlight;
                result.NetBirdVersion = versionNetBird;
                result.MoonlightExe = moonlightExe;
                return result;
            }
            catch (Exception ex)
            {
                Log("ERROR: " + ex.ToString());
                throw;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(_tempDir))
                    {
                        Directory.Delete(_tempDir, true);
                    }
                }
                catch
                {
                    // best effort cleanup
                }
            }
        }

        private static string DownloadText(string url)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "LegionGames-Installer/1.0";
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static Dictionary<string, object> ParseObject(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
            Dictionary<string, object> obj = serializer.Deserialize<Dictionary<string, object>>(json);
            if (obj == null)
            {
                throw new InvalidDataException("Empty manifest");
            }
            return obj;
        }

        private static string GetString(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj.TryGetValue(key, out value) && value != null)
            {
                return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            return "";
        }

        private static Dictionary<string, object> GetAsset(Dictionary<string, object> manifest, string name)
        {
            object assetsObj;
            if (!manifest.TryGetValue("assets", out assetsObj))
            {
                throw new InvalidDataException("Manifest has no assets");
            }
            Dictionary<string, object> assets = assetsObj as Dictionary<string, object>;
            if (assets == null)
            {
                throw new InvalidDataException("Manifest assets are invalid");
            }
            object assetObj;
            if (!assets.TryGetValue(name, out assetObj))
            {
                throw new InvalidDataException("Manifest has no asset '" + name + "'");
            }
            Dictionary<string, object> asset = assetObj as Dictionary<string, object>;
            if (asset == null)
            {
                throw new InvalidDataException("Manifest asset '" + name + "' is invalid");
            }
            return asset;
        }

        private static string GetUrl(Dictionary<string, object> asset)
        {
            string url = GetString(asset, "url");
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidDataException("Asset URL must be HTTPS");
            }
            return url;
        }

        private static string GetHash(Dictionary<string, object> asset)
        {
            return GetString(asset, "sha256").ToLowerInvariant();
        }

        private static long GetSize(Dictionary<string, object> asset)
        {
            object value;
            if (asset.TryGetValue("size", out value) && value != null)
            {
                return Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }
            return 0;
        }

        private static void VerifyMoonlightManifest(Dictionary<string, object> manifest)
        {
            object signaturesObj;
            if (!manifest.TryGetValue("signatures", out signaturesObj))
            {
                throw new InvalidDataException("Moonlight manifest signatures are missing");
            }
            object[] signatures = signaturesObj as object[];
            if (signatures == null || signatures.Length == 0)
            {
                throw new InvalidDataException("Moonlight manifest signatures are invalid");
            }
            bool hasEd = false;
            string rsaSig = null;
            for (int i = 0; i < signatures.Length; i++)
            {
                Dictionary<string, object> sig = signatures[i] as Dictionary<string, object>;
                if (sig == null)
                {
                    continue;
                }
                string alg = GetString(sig, "alg");
                if (alg == "ed25519")
                {
                    hasEd = true;
                }
                else if (alg == "rsa-pss-sha256")
                {
                    rsaSig = GetString(sig, "signature");
                }
            }
            if (!hasEd || string.IsNullOrEmpty(rsaSig))
            {
                throw new InvalidDataException("Moonlight manifest signatures are incomplete");
            }

            Dictionary<string, object> unsigned = new Dictionary<string, object>();
            foreach (KeyValuePair<string, object> pair in manifest)
            {
                if (pair.Key != "signatures")
                {
                    unsigned[pair.Key] = pair.Value;
                }
            }
            byte[] canonical = Encoding.UTF8.GetBytes(CanonicalJson.Serialize(unsigned));
            byte[] signature = Base64UrlDecode(rsaSig);
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
            {
                rsa.FromXmlString(PublicKeys.MoonlightProdRsaXml);
                if (!rsa.VerifyData(canonical, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
                {
                    throw new CryptographicException("Moonlight manifest RSA-PSS signature is invalid");
                }
            }
        }

        private void DownloadFile(string url, string path, string expectedSha256, long expectedSize, Action<long, long> progress)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "LegionGames-Installer/1.0";
            request.Timeout = 60000;
            request.ReadWriteTimeout = 60000;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[128 * 1024];
                long total = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    total += read;
                    if (progress != null)
                    {
                        progress(total, response.ContentLength);
                    }
                }
            }
            FileInfo info = new FileInfo(path);
            if (expectedSize > 0 && info.Length != expectedSize)
            {
                throw new InvalidDataException("Size mismatch for " + Path.GetFileName(path));
            }
            string actualHash;
            using (SHA256 sha = SHA256.Create())
            using (FileStream input = File.OpenRead(path))
            {
                actualHash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            }
            if (!string.Equals(actualHash, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new CryptographicException("SHA-256 mismatch for " + Path.GetFileName(path));
            }
        }

        private static int RunInstaller(string fileName, string arguments, string name)
        {
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = fileName;
            info.Arguments = arguments;
            info.UseShellExecute = true;
            info.WorkingDirectory = Path.GetDirectoryName(fileName);
            using (Process process = Process.Start(info))
            {
                if (process == null)
                {
                    throw new InvalidOperationException("Could not start " + name + " installer");
                }
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static string FindMoonlight()
        {
            string[] roots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root))
                {
                    continue;
                }
                string[] candidates = new string[]
                {
                    Path.Combine(root, "Moonlight Game Streaming", "Moonlight.exe"),
                    Path.Combine(root, "Moonlight", "Moonlight.exe"),
                    Path.Combine(root, "Programs", "Moonlight", "Moonlight.exe")
                };
                foreach (string candidate in candidates)
                {
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            return null;
        }

        private static bool IsArm64()
        {
            string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "";
            string archW6432 = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? "";
            return string.Equals(arch, "ARM64", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(archW6432, "ARM64", StringComparison.OrdinalIgnoreCase);
        }

        private static byte[] Base64UrlDecode(string value)
        {
            string s = value.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
            }
            return Convert.FromBase64String(s);
        }
    }

    internal static class CanonicalJson
    {
        public static string Serialize(object value)
        {
            StringBuilder sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, object value)
        {
            if (value == null)
            {
                sb.Append("null");
            }
            else if (value is string)
            {
                WriteString(sb, (string)value);
            }
            else if (value is bool)
            {
                sb.Append(((bool)value) ? "true" : "false");
            }
            else if (value is Dictionary<string, object>)
            {
                Dictionary<string, object> dict = (Dictionary<string, object>)value;
                List<string> keys = new List<string>(dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                sb.Append('{');
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteString(sb, keys[i]);
                    sb.Append(':');
                    Write(sb, dict[keys[i]]);
                }
                sb.Append('}');
            }
            else if (value is object[])
            {
                object[] array = (object[])value;
                sb.Append('[');
                for (int i = 0; i < array.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    Write(sb, array[i]);
                }
                sb.Append(']');
            }
            else if (value is IDictionary<string, object>)
            {
                IDictionary<string, object> dict = (IDictionary<string, object>)value;
                List<string> keys = new List<string>(dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                sb.Append('{');
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteString(sb, keys[i]);
                    sb.Append(':');
                    Write(sb, dict[keys[i]]);
                }
                sb.Append('}');
            }
            else if (value is System.Collections.IEnumerable)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in (System.Collections.IEnumerable)value)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Write(sb, item);
                }
                sb.Append(']');
            }
            else if (value is IFormattable)
            {
                sb.Append(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
            }
            else
            {
                WriteString(sb, Convert.ToString(value, CultureInfo.InvariantCulture));
            }
        }

        private static void WriteString(StringBuilder sb, string value)
        {
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
