using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Katvera.Core;

/// <summary>
/// File layout: magic, salt, then AES-256-GCM chunks. Each chunk is [last flag][length][tag][data]. The chunk number is the
/// nonce, which is safe because every file has its own salt and so its own key. Inside: gzip of JSON plus files.
/// </summary>
internal sealed class ProfileBackup(KatveraPaths paths, ProfileStore profiles) : IProfileBackup
{
    private static readonly byte[] Magic = "KATVERA1"u8.ToArray();
    private const int Iterations = 600_000, ChunkSize = 1 << 20;
    // Rebuilt by the app, large, or held by a running one.
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cache", "Code Cache", "GPUCache", "CachedData", "CachedExtensionVSIXs", "DawnGraphiteCache", "DawnWebGPUCache",
        "ShaderCache", "GrShaderCache", "GraphiteDawnCache", "Crashpad", "cache2", "lockfile", "parent.lock"
    };

    private static InvalidDataException Bad(Exception? inner = null) => new InvalidDataException("Parola yanlış veya yedek dosyası bozuk.", inner)
        .WithText("Parola yanlış veya yedek dosyası bozuk.", "Wrong password or damaged backup file.");

    public void Export(CloneProfile profile, string file, string password)
    {
        if (password.Length < 8) throw new ArgumentException("Parola en az 8 karakter olmalı.").WithText("Parola en az 8 karakter olmalı.", "The password needs at least 8 characters.");
        if (profile.Method == IsolationMethod.PersistentVm)
            throw new InvalidOperationException("Sanal makineler yedeklenemez.").WithText("Sanal makineler bu yöntemle yedeklenemez.", "Virtual machines cannot be backed up this way.");
        if (profiles.Running([profile.Id], default).Count > 0)
            throw new InvalidOperationException("Önce çalışan profili kapatın.").WithText("Önce çalışan profili kapatın.", "Close the running profile first.");
        var folder = paths.ProfileData(profile.Id);
        profiles.EnsureSafe(folder);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Create(temp))
            {
                var salt = RandomNumberGenerator.GetBytes(16);
                output.Write(Magic);
                output.Write(salt);
                using var sealing = new SealStream(output, Key(password, salt));
                using var zip = new GZipStream(sealing, CompressionLevel.Fastest);
                using var writer = new BinaryWriter(zip, Encoding.UTF8);
                writer.Write(JsonSerializer.Serialize(profile, JsonStore.Options));
                if (Directory.Exists(folder))
                    foreach (var path in Files(new(folder)))
                    {
                        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        var length = source.Length;
                        writer.Write(Path.GetRelativePath(folder, path));
                        writer.Write(length);
                        Copy(source, zip, length);
                    }
                writer.Write("");
            }
            File.Move(temp, file, true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private static IEnumerable<string> Files(DirectoryInfo folder)
    {
        foreach (var item in folder.EnumerateFileSystemInfos())
        {
            if (Skipped.Contains(item.Name) || item.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            if (item is not DirectoryInfo directory) yield return item.FullName;
            else
                foreach (var file in Files(directory)) yield return file;
        }
    }

    public CloneProfile Import(string file, string password)
    {
        var id = Guid.NewGuid();
        var folder = paths.ProfileData(id);
        profiles.EnsureSafe(folder);
        try
        {
            using var input = File.OpenRead(file);
            var header = new byte[Magic.Length + 16];
            if (input.ReadAtLeast(header, header.Length, false) != header.Length || !header.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw Bad();
            using var opening = new OpenStream(input, Key(password, header[Magic.Length..]));
            using var zip = new GZipStream(opening, CompressionMode.Decompress);
            using var reader = new BinaryReader(zip, Encoding.UTF8);
            var profile = JsonSerializer.Deserialize<CloneProfile>(reader.ReadString(), JsonStore.Options) ?? throw Bad();
            Directory.CreateDirectory(folder);
            for (string name; (name = reader.ReadString()).Length > 0;)
            {
                var target = Path.GetFullPath(Path.Combine(folder, name));
                if (!target.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw Bad();
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var stream = new FileStream(target, FileMode.CreateNew);
                Copy(zip, stream, reader.ReadInt64());
            }
            // Reaches the last chunk, so a file that was cut short is noticed.
            if (zip.ReadByte() != -1) throw Bad();
            opening.RequireEnd();
            return profile with { Id = id, LastLaunchedAt = null, CreatedAt = DateTimeOffset.Now };
        }
        catch (Exception ex)
        {
            // Partly restored files of a profile that was never saved.
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            if (ex is CryptographicException or EndOfStreamException or JsonException or FormatException) throw Bad(ex);
            if (ex is InvalidDataException && ex.GetLocalizedText() == null) throw Bad(ex);
            throw;
        }
    }

    private static byte[] Key(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);

    private static void Copy(Stream from, Stream to, long length)
    {
        if (length < 0) throw Bad();
        var buffer = new byte[81920];
        while (length > 0)
        {
            int read = from.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
            if (read == 0) throw new EndOfStreamException();
            to.Write(buffer, 0, read);
            length -= read;
        }
    }

    private abstract class ChunkStream(byte[] key) : Stream
    {
        protected readonly AesGcm Aes = new(key, 16);
        protected readonly byte[] Buffer = new byte[ChunkSize];
        private long number;

        protected byte[] NextNonce()
        {
            var nonce = new byte[12];
            BinaryPrimitives.WriteInt64LittleEndian(nonce, number++);
            return nonce;
        }

        public override bool CanSeek => false;
        public override bool CanRead => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class SealStream(Stream output, byte[] key) : ChunkStream(key)
    {
        private int used;
        private bool closed;
        public override bool CanWrite => true;

        public override void Write(byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                if (used == ChunkSize) Seal(false);
                int part = Math.Min(count, ChunkSize - used);
                System.Buffer.BlockCopy(buffer, offset, Buffer, used, part);
                (used, offset, count) = (used + part, offset + part, count - part);
            }
        }

        private void Seal(bool last)
        {
            var header = new byte[5];
            header[0] = last ? (byte)1 : (byte)0;
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(1), used);
            var data = new byte[used];
            var tag = new byte[16];
            Aes.Encrypt(NextNonce(), Buffer.AsSpan(0, used), data, tag, header);
            output.Write(header);
            output.Write(tag);
            output.Write(data);
            used = 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !closed)
            {
                closed = true;
                Seal(true);
                Aes.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    private sealed class OpenStream(Stream input, byte[] key) : ChunkStream(key)
    {
        private int used, position;
        private bool last;
        public override bool CanRead => true;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == 0) return 0;
            while (position == used)
            {
                if (last) return 0;
                Next();
            }
            int part = Math.Min(count, used - position);
            System.Buffer.BlockCopy(Buffer, position, buffer, offset, part);
            position += part;
            return part;
        }

        private void Next()
        {
            var header = new byte[21];
            input.ReadExactly(header);
            int length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(1));
            if (length is < 0 or > ChunkSize) throw Bad();
            var data = new byte[length];
            input.ReadExactly(data);
            Aes.Decrypt(NextNonce(), data, header.AsSpan(5), Buffer.AsSpan(0, length), header.AsSpan(0, 5));
            (used, position, last) = (length, 0, header[0] == 1);
        }

        public void RequireEnd()
        {
            while (!last) Next();
            if (input.ReadByte() != -1) throw Bad();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Aes.Dispose();
            base.Dispose(disposing);
        }
    }
}
