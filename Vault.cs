using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace Keybox
{
    internal sealed class VaultState
    {
        public int version { get; set; }
        public List<Category> categories { get; set; }
        public List<Record> records { get; set; }
        public string theme { get; set; }
        public string[] shortcut { get; set; }

        public static VaultState Empty()
        {
            return new VaultState { version = 1, categories = new List<Category>(), records = new List<Record>(), theme = "formal", shortcut = new[] { "Alt", "Q" } };
        }
    }

    internal sealed class Category
    {
        public string id { get; set; }
        public string name { get; set; }
    }

    internal sealed class Record
    {
        public int id { get; set; }
        public string name { get; set; }
        public string category { get; set; }
        public string environment { get; set; }
        public string labels { get; set; }
        public string address { get; set; }
        public string account { get; set; }
        public string secret { get; set; }
        public string note { get; set; }
        public bool favorite { get; set; }
    }

    internal sealed class Vault
    {
        internal const int MaxBytes = 16 * 1024 * 1024;
        private const int NonceBytes = 12;
        private const int KeyBytes = 32;
        private const int AuthenticationTagBits = 128;
        private static readonly byte[] Header = Encoding.ASCII.GetBytes("KEYBOX-BACKUP-1\n");
        private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Keybox/Vault/v1");
        internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 20 };
        private readonly string path;
        internal VaultState State { get; private set; }

        internal Vault(string path)
        {
            this.path = path;
            State = File.Exists(path) ? ReadLocal(path) : VaultState.Empty();
        }

        internal static VaultState Parse(string json)
        {
            var state = Json.Deserialize<VaultState>(json);
            Validate(state);
            foreach (var entry in state.records)
            {
                string label;
                if (LegacyLabels.TryGetValue(entry.environment ?? "", out label))
                {
                    var labels = Tags(entry.labels).ToList();
                    if (!labels.Any(value => string.Equals(NormalName(value), label, StringComparison.OrdinalIgnoreCase))) labels.Add(label);
                    entry.labels = string.Join("，", labels);
                }
                entry.environment = "";
            }
            return state;
        }

        private static readonly Dictionary<string, string> LegacyLabels = new Dictionary<string, string>
        {
            { "prod", "生产" }, { "test", "测试" }, { "dev", "开发" }, { "local", "本地" }
        };

        private static IEnumerable<string> Tags(string text)
        {
            return text.Split(',', '，', '、').Select(value => value.Trim()).Where(value => value.Length != 0);
        }

        internal void Save(VaultState state)
        {
            Validate(state);
            var data = Encoding.UTF8.GetBytes(Json.Serialize(state));
            try
            {
                if (data.Length > MaxBytes - 4096) throw new InvalidDataException("资料库超过大小限制。");
                WriteAtomic(path, ProtectedData.Protect(data, Purpose, DataProtectionScope.CurrentUser));
                State = state;
            }
            finally { Array.Clear(data, 0, data.Length); }
        }

        internal string Export(string destination)
        {
            var key = RandomBytes(KeyBytes);
            var nonce = RandomBytes(NonceBytes);
            var data = Encoding.UTF8.GetBytes(Json.Serialize(State));
            try
            {
                var encrypted = Transform(true, key, nonce, data);
                WriteAtomic(destination, Header.Concat(nonce).Concat(encrypted).ToArray());
                return Convert.ToBase64String(key).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }
            finally
            {
                Array.Clear(key, 0, key.Length);
                Array.Clear(data, 0, data.Length);
            }
        }

        internal static VaultState ReadBackup(string source, string code)
        {
            if (code == null || code.Trim().Length != 43) throw new InvalidDataException("请输入完整的恢复码。");
            byte[] key;
            try { key = Convert.FromBase64String(code.Trim().Replace('-', '+').Replace('_', '/') + "="); }
            catch (FormatException) { throw new InvalidDataException("恢复码格式不正确。"); }
            byte[] data = null;
            try
            {
                var file = ReadLimited(source);
                if (file.Length < Header.Length + NonceBytes + AuthenticationTagBits / 8 || !file.Take(Header.Length).SequenceEqual(Header))
                    throw new InvalidDataException("无法识别该备份格式。");
                data = Transform(false, key, file.Skip(Header.Length).Take(NonceBytes).ToArray(), file.Skip(Header.Length + NonceBytes).ToArray());
                return Parse(Encoding.UTF8.GetString(data));
            }
            catch (InvalidCipherTextException) { throw new InvalidDataException("恢复码错误，或备份文件已损坏。"); }
            finally
            {
                Array.Clear(key, 0, key.Length);
                if (data != null) Array.Clear(data, 0, data.Length);
            }
        }

        internal static VaultState Merge(VaultState current, VaultState imported, out int added)
        {
            var result = Parse(Json.Serialize(current));
            var map = new Dictionary<string, string> { { "", "" } };
            var categoriesByName = result.categories.ToDictionary(entry => NormalName(entry.name), entry => entry, StringComparer.OrdinalIgnoreCase);
            foreach (var category in imported.categories)
            {
                var name = NormalName(category.name);
                Category existing;
                if (!categoriesByName.TryGetValue(name, out existing))
                {
                    existing = new Category { id = Guid.NewGuid().ToString("N"), name = category.name };
                    result.categories.Add(existing);
                    categoriesByName.Add(name, existing);
                }
                map.Add(category.id, existing.id);
            }
            var nextId = result.records.Count == 0 ? 1 : result.records.Max(entry => entry.id) + 1;
            var identities = new HashSet<Tuple<string, string, string, string, string>>(result.records.Select(Identity));
            added = 0;
            foreach (var entry in imported.records)
            {
                var record = Json.Deserialize<Record>(Json.Serialize(entry));
                record.category = map[entry.category];
                if (!identities.Add(Identity(record))) continue;
                record.id = nextId++;
                result.records.Add(record);
                added++;
            }
            if (current.records.Count == 0 && current.categories.Count == 0) result.theme = imported.theme;
            return result;
        }

        private static Tuple<string, string, string, string, string> Identity(Record entry)
        {
            var name = string.IsNullOrEmpty(entry.address) && string.IsNullOrEmpty(entry.account) ? NormalName(entry.name).ToUpperInvariant() : "";
            var tags = string.Join("，", Tags(entry.labels).Select(label => NormalName(label).ToUpperInvariant()).Distinct().OrderBy(label => label, StringComparer.Ordinal));
            return Tuple.Create(entry.category, tags, entry.address, entry.account, name);
        }

        private static VaultState ReadLocal(string source)
        {
            var data = ProtectedData.Unprotect(ReadLimited(source), Purpose, DataProtectionScope.CurrentUser);
            try { return Parse(Encoding.UTF8.GetString(data)); }
            finally { Array.Clear(data, 0, data.Length); }
        }

        private static byte[] ReadLimited(string source)
        {
            using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length == 0 || stream.Length > MaxBytes) throw new InvalidDataException("文件为空或超过大小限制。");
                using (var reader = new BinaryReader(stream)) return reader.ReadBytes((int)stream.Length);
            }
        }

        private static void WriteAtomic(string destination, byte[] contents)
        {
            var directory = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(directory);
            var temp = Path.Combine(directory, ".keybox-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(contents, 0, contents.Length);
                    stream.Flush(true);
                }
                if (File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static byte[] Transform(bool encrypt, byte[] key, byte[] nonce, byte[] payload)
        {
            var cipher = new GcmBlockCipher(new AesEngine());
            cipher.Init(encrypt, new AeadParameters(new KeyParameter(key), AuthenticationTagBits, nonce, Header));
            var output = new byte[cipher.GetOutputSize(payload.Length)];
            try
            {
                var count = cipher.ProcessBytes(payload, 0, payload.Length, output, 0);
                cipher.DoFinal(output, count);
                return output;
            }
            catch { Array.Clear(output, 0, output.Length); throw; }
        }

        private static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return bytes;
        }

        private static string NormalName(string name) { return name.Normalize(NormalizationForm.FormKC).Trim(); }

        internal static void Validate(VaultState state)
        {
            if (state == null || state.version != 1 || state.categories == null || state.records == null || state.categories.Count > 500 || state.records.Count > 10000)
                throw new InvalidDataException("无法读取资料库，或记录数量超过限制。");
            if (!new[] { "formal", "glass", "gold" }.Contains(state.theme) || !Shortcut.Valid(state.shortcut))
                throw new InvalidDataException("资料库设置无效。");
            var ids = new HashSet<string> { "" };
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "未分类" };
            foreach (var category in state.categories)
            {
                if (category == null || !ValidText(category.name, 20, true) || category.id == null || !System.Text.RegularExpressions.Regex.IsMatch(category.id, "^[a-f0-9]{32}$") || !ids.Add(category.id) || !names.Add(NormalName(category.name)))
                    throw new InvalidDataException("分类名称重复或格式无效。");
            }
            var numbers = new HashSet<int>();
            foreach (var entry in state.records)
            {
                if (entry == null || entry.id <= 0 || entry.id >= 1000000000 || !numbers.Add(entry.id) || !ids.Contains(entry.category) ||
                    (!string.IsNullOrEmpty(entry.environment) && !LegacyLabels.ContainsKey(entry.environment)) || !ValidText(entry.name, 70, true) ||
                    !ValidText(entry.labels, 110) || !ValidText(entry.address, 350) || !ValidText(entry.account, 128) || !ValidText(entry.secret, 128) || !ValidText(entry.note, 400))
                    throw new InvalidDataException("记录内容或分类无效。");
            }
        }

        private static bool ValidText(string value, int max, bool required = false)
        {
            return value != null && value.Length <= max && (!required || !string.IsNullOrWhiteSpace(value));
        }
    }

    internal static class Shortcut
    {
        internal static bool Valid(string[] keys)
        {
            if (keys == null || keys.Length < 2 || keys.Length > 4) return false;
            if (keys.Length == 2 && keys[0] == "Ctrl" && keys[1] != null && "ACVXZY".Contains(keys[1])) return false;
            var modifiers = keys.Take(keys.Length - 1).ToArray();
            return modifiers.All(value => value == "Ctrl" || value == "Alt" || value == "Shift") && modifiers.Distinct().Count() == modifiers.Length &&
                (modifiers.Contains("Ctrl") || modifiers.Contains("Alt")) && keys.Last() != null && System.Text.RegularExpressions.Regex.IsMatch(keys.Last(), "^[A-Z0-9]$");
        }
    }
}
