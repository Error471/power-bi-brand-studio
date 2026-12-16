using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BrandStudio.Core.Common;

namespace BrandStudio.Core.PowerBI.Pbix;

/// <summary>Entrada del directorio central de un ZIP.</summary>
public sealed class ZipEntryInfo
{
    public required string Name { get; init; }
    public ushort Method { get; init; }
    public ushort Flags { get; init; }
    public uint Crc { get; init; }
    public long CompressedSize { get; init; }
    public long UncompressedSize { get; init; }
    public long LocalHeaderOffset { get; init; }
    public ushort ModTime { get; init; }
    public ushort ModDate { get; init; }
    /// <summary>Bytes originales del registro del directorio central (para copia fiel).</summary>
    internal byte[] CentralRecord { get; init; } = [];
    internal int Index { get; init; }
}

/// <summary>
/// Lector y reescritor ZIP de bajo nivel para paquetes PBIX.
/// Las entradas no modificadas se copian en bruto (cabecera local + datos comprimidos), por lo que
/// partes críticas como DataModel conservan exactamente sus bytes y su método de compresión.
/// No admite ZIP64 en la reescritura (paquetes &gt; 4 GB); en ese caso se notifica de forma explícita.
/// </summary>
public sealed class ZipPackage
{
    private const uint SigLocal = 0x04034b50, SigCentral = 0x02014b50, SigEnd = 0x06054b50;
    private const uint SigZip64Locator = 0x07064b50, SigZip64End = 0x06064b50, SigDescriptor = 0x08074b50;

    public string FilePath { get; }
    public IReadOnlyList<ZipEntryInfo> Entries { get; }
    public bool UsesZip64 { get; }
    private readonly Dictionary<string, ZipEntryInfo> _byName;

    private ZipPackage(string path, List<ZipEntryInfo> entries, bool zip64)
    {
        FilePath = path;
        Entries = entries;
        UsesZip64 = zip64;
        _byName = new Dictionary<string, ZipEntryInfo>(StringComparer.Ordinal);
        foreach (var e in entries) _byName.TryAdd(e.Name, e);
    }

    public bool Contains(string name) => _byName.ContainsKey(name);
    public ZipEntryInfo? Find(string name) => _byName.GetValueOrDefault(name);

    public static bool LooksLikeZip(string path)
    {
        using var fs = File.OpenRead(path);
        Span<byte> sig = stackalloc byte[4];
        return fs.Read(sig) == 4 && BinaryPrimitives.ReadUInt32LittleEndian(sig) == SigLocal;
    }

    /// <summary>Indica si el archivo es un contenedor OLE/CFB (PBIX cifrado por etiqueta de confidencialidad con protección).</summary>
    public static bool LooksLikeCompoundFile(string path)
    {
        using var fs = File.OpenRead(path);
        Span<byte> sig = stackalloc byte[8];
        return fs.Read(sig) == 8 && sig.SequenceEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 });
    }

    public static ZipPackage Open(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var length = fs.Length;
        if (length < 22) throw new BrandStudioException(ErrorCode.CorruptFile, "El archivo es demasiado pequeño para ser un paquete válido.");
        var tailLen = (int)Math.Min(length, 65557);
        var tail = new byte[tailLen];
        fs.Seek(length - tailLen, SeekOrigin.Begin);
        fs.ReadExactly(tail);
        var eocd = -1;
        for (var i = tailLen - 22; i >= 0; i--)
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i)) == SigEnd) { eocd = i; break; }
        if (eocd < 0) throw new BrandStudioException(ErrorCode.CorruptFile, "No se encontró el directorio central del paquete (archivo incompleto o dañado).");

        long cdCount = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(eocd + 10));
        long cdSize = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(eocd + 12));
        long cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(eocd + 16));
        var zip64 = false;
        if (eocd >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(eocd - 20)) == SigZip64Locator)
        {
            var z64Offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(tail.AsSpan(eocd - 20 + 8));
            var buf = new byte[56];
            fs.Seek(z64Offset, SeekOrigin.Begin);
            fs.ReadExactly(buf);
            if (BinaryPrimitives.ReadUInt32LittleEndian(buf) != SigZip64End)
                throw new BrandStudioException(ErrorCode.CorruptFile, "Registro ZIP64 no válido.");
            cdCount = (long)BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(32));
            cdSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(40));
            cdOffset = (long)BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(48));
            zip64 = true;
        }
        if (cdOffset + cdSize > length || cdSize > int.MaxValue)
            throw new BrandStudioException(ErrorCode.CorruptFile, "El directorio central está fuera de los límites del archivo.");

        var cd = new byte[cdSize];
        fs.Seek(cdOffset, SeekOrigin.Begin);
        fs.ReadExactly(cd);
        var entries = new List<ZipEntryInfo>((int)Math.Min(cdCount, 100000));
        var p = 0;
        for (var i = 0; i < cdCount; i++)
        {
            if (p + 46 > cd.Length || BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p)) != SigCentral)
                throw new BrandStudioException(ErrorCode.CorruptFile, "Entrada del directorio central dañada.");
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 8));
            var method = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 10));
            var time = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 12));
            var date = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 14));
            var crc = BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p + 16));
            long csize = BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p + 20));
            long usize = BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p + 24));
            int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 28));
            int extraLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 30));
            int commentLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 32));
            long offset = BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p + 42));
            var recordLen = 46 + nameLen + extraLen + commentLen;
            if (p + recordLen > cd.Length) throw new BrandStudioException(ErrorCode.CorruptFile, "Entrada del directorio central truncada.");
            var nameBytes = cd.AsSpan(p + 46, nameLen);
            var name = (flags & 0x800) != 0 ? Encoding.UTF8.GetString(nameBytes) : Encoding.Latin1.GetString(nameBytes);
            if (usize == 0xFFFFFFFF || csize == 0xFFFFFFFF || offset == 0xFFFFFFFF)
            {
                zip64 = true;
                var extra = cd.AsSpan(p + 46 + nameLen, extraLen);
                var q = 0;
                while (q + 4 <= extra.Length)
                {
                    var id = BinaryPrimitives.ReadUInt16LittleEndian(extra[q..]);
                    var sz = BinaryPrimitives.ReadUInt16LittleEndian(extra[(q + 2)..]);
                    if (id == 1)
                    {
                        var r = q + 4;
                        if (usize == 0xFFFFFFFF) { usize = (long)BinaryPrimitives.ReadUInt64LittleEndian(extra[r..]); r += 8; }
                        if (csize == 0xFFFFFFFF) { csize = (long)BinaryPrimitives.ReadUInt64LittleEndian(extra[r..]); r += 8; }
                        if (offset == 0xFFFFFFFF) { offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(extra[r..]); }
                        break;
                    }
                    q += 4 + sz;
                }
            }
            if (!PathSafety.IsSafeRelativePath(name) && !name.EndsWith('/'))
                throw new BrandStudioException(ErrorCode.UnsafeContent, $"El paquete contiene una ruta no permitida: {name}");
            if (method != 0 && method != 8)
                throw new BrandStudioException(ErrorCode.UnsupportedFormat, $"Método de compresión no soportado ({method}) en {name}.");
            if ((flags & 0x1) != 0)
                throw new BrandStudioException(ErrorCode.EncryptedOrProtected, "El paquete contiene entradas cifradas.");
            entries.Add(new ZipEntryInfo
            {
                Name = name, Method = method, Flags = flags, Crc = crc, CompressedSize = csize, UncompressedSize = usize,
                LocalHeaderOffset = offset, ModTime = time, ModDate = date, CentralRecord = cd.AsSpan(p, recordLen).ToArray(), Index = i,
            });
            p += recordLen;
        }
        return new ZipPackage(path, entries, zip64);
    }

    /// <summary>Lee el contenido descomprimido de una entrada.</summary>
    public byte[] ReadAllBytes(string name, long maxBytes = 512L * 1024 * 1024)
    {
        var e = Find(name) ?? throw new BrandStudioException(ErrorCode.CorruptFile, $"Falta la parte {name} en el paquete.");
        if (e.UncompressedSize > maxBytes)
            throw new BrandStudioException(ErrorCode.UnsupportedFormat, $"La parte {name} excede el tamaño admitido para lectura en memoria.");
        using var s = OpenRead(e);
        var buffer = new byte[e.UncompressedSize];
        s.ReadExactly(buffer);
        return buffer;
    }

    public Stream OpenRead(ZipEntryInfo e)
    {
        var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var dataStart = GetDataStart(fs, e);
        fs.Seek(dataStart, SeekOrigin.Begin);
        Stream raw = new SubStream(fs, dataStart, e.CompressedSize);
        return e.Method == 8 ? new DeflateStream(raw, CompressionMode.Decompress) : raw;
    }

    /// <summary>Calcula el SHA-256 del contenido descomprimido de una entrada (en streaming).</summary>
    public string HashEntry(string name)
    {
        var e = Find(name) ?? throw new BrandStudioException(ErrorCode.CorruptFile, $"Falta la parte {name} en el paquete.");
        using var s = OpenRead(e);
        return Hashing.Sha256Stream(s);
    }

    /// <summary>Verifica la integridad de todas las entradas (CRC). Devuelve las entradas dañadas.</summary>
    public List<string> VerifyCrc(CancellationToken ct = default, Func<ZipEntryInfo, bool>? filter = null)
    {
        var bad = new List<string>();
        var buffer = new byte[1 << 16];
        foreach (var e in Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (filter != null && !filter(e)) continue;
            try
            {
                using var s = OpenRead(e);
                var crc = 0xFFFFFFFFu;
                int n;
                long total = 0;
                while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
                {
                    crc = Crc32Update(crc, buffer.AsSpan(0, n));
                    total += n;
                }
                if ((crc ^ 0xFFFFFFFFu) != e.Crc || total != e.UncompressedSize) bad.Add(e.Name);
            }
            catch (Exception) { bad.Add(e.Name); }
        }
        return bad;
    }

    private static readonly uint[] CrcTable = BuildCrcTable();
    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++) { var c = i; for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[i] = c; }
        return t;
    }
    private static uint Crc32Update(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static long GetDataStart(FileStream fs, ZipEntryInfo e)
    {
        Span<byte> h = stackalloc byte[30];
        fs.Seek(e.LocalHeaderOffset, SeekOrigin.Begin);
        fs.ReadExactly(h);
        if (BinaryPrimitives.ReadUInt32LittleEndian(h) != SigLocal)
            throw new BrandStudioException(ErrorCode.CorruptFile, $"Cabecera local dañada en {e.Name}.");
        var nameLen = BinaryPrimitives.ReadUInt16LittleEndian(h[26..]);
        var extraLen = BinaryPrimitives.ReadUInt16LittleEndian(h[28..]);
        return e.LocalHeaderOffset + 30 + nameLen + extraLen;
    }

    /// <summary>
    /// Reescribe el paquete en <paramref name="destination"/>. Las entradas se mantienen en su orden original.
    /// <paramref name="replacements"/>: nombre → contenido nuevo (sin comprimir). <paramref name="removals"/>: entradas a omitir.
    /// <paramref name="additions"/>: entradas nuevas añadidas al final (antes de otras partes no se altera el orden).
    /// </summary>
    public void Rewrite(string destination, IReadOnlyDictionary<string, byte[]> replacements, IReadOnlyCollection<string> removals,
        IReadOnlyList<KeyValuePair<string, byte[]>> additions, CancellationToken ct = default)
    {
        if (UsesZip64)
            throw new BrandStudioException(ErrorCode.UnsupportedFormat, "El paquete utiliza ZIP64 (más de 4 GB). La reescritura directa no está soportada para este tamaño.");
        foreach (var a in additions)
            if (!PathSafety.IsSafeRelativePath(a.Key)) throw new BrandStudioException(ErrorCode.UnsafeContent, $"Nombre de entrada no válido: {a.Key}");

        using var src = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var dst = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        var central = new MemoryStream();
        var written = 0;
        var removeSet = new HashSet<string>(removals, StringComparer.Ordinal);
        var buffer = new byte[1 << 20];

        foreach (var e in Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (removeSet.Contains(e.Name)) continue;
            var newOffset = dst.Position;
            if (replacements.TryGetValue(e.Name, out var content))
            {
                WriteNewEntry(dst, central, e.Name, content, e.Method, e.ModTime, e.ModDate, e.CentralRecord);
            }
            else
            {
                // Copia en bruto: cabecera local + datos + descriptor (si existe)
                var dataStart = GetDataStart(src, e);
                var end = dataStart + e.CompressedSize;
                if ((e.Flags & 0x8) != 0)
                {
                    var sig = new byte[4];
                    src.Seek(end, SeekOrigin.Begin);
                    src.ReadExactly(sig);
                    end += BinaryPrimitives.ReadUInt32LittleEndian(sig) == SigDescriptor ? 16 : 12;
                }
                CopyRange(src, dst, e.LocalHeaderOffset, end - e.LocalHeaderOffset, buffer, ct);
                var rec = (byte[])e.CentralRecord.Clone();
                if (newOffset > uint.MaxValue - 1)
                    throw new BrandStudioException(ErrorCode.UnsupportedFormat, "El paquete resultante supera 4 GB (ZIP64 no soportado).");
                BinaryPrimitives.WriteUInt32LittleEndian(rec.AsSpan(42), (uint)newOffset);
                central.Write(rec);
            }
            written++;
        }
        var now = DateTime.Now;
        var (t, d) = ToDosTime(now);
        foreach (var a in additions)
        {
            ct.ThrowIfCancellationRequested();
            WriteNewEntry(dst, central, a.Key, a.Value, 8, t, d, null);
            written++;
        }
        var cdOffset = dst.Position;
        central.Position = 0;
        central.CopyTo(dst);
        var cdSize = dst.Position - cdOffset;
        if (written > ushort.MaxValue || cdOffset > uint.MaxValue)
            throw new BrandStudioException(ErrorCode.UnsupportedFormat, "El paquete resultante requiere ZIP64, que no está soportado.");
        Span<byte> end2 = stackalloc byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(end2, SigEnd);
        BinaryPrimitives.WriteUInt16LittleEndian(end2[4..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(end2[6..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(end2[8..], (ushort)written);
        BinaryPrimitives.WriteUInt16LittleEndian(end2[10..], (ushort)written);
        BinaryPrimitives.WriteUInt32LittleEndian(end2[12..], (uint)cdSize);
        BinaryPrimitives.WriteUInt32LittleEndian(end2[16..], (uint)cdOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(end2[20..], 0);
        dst.Write(end2);
        dst.Flush(true);
    }

    private static void CopyRange(Stream src, Stream dst, long offset, long length, byte[] buffer, CancellationToken ct)
    {
        src.Seek(offset, SeekOrigin.Begin);
        var remaining = length;
        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();
            var n = src.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (n <= 0) throw new BrandStudioException(ErrorCode.CorruptFile, "Lectura incompleta del paquete de origen.");
            dst.Write(buffer, 0, n);
            remaining -= n;
        }
    }

    private static void WriteNewEntry(Stream dst, Stream central, string name, byte[] content, ushort method, ushort time, ushort date, byte[]? originalCentral)
    {
        var offset = dst.Position;
        if (offset > uint.MaxValue - 1) throw new BrandStudioException(ErrorCode.UnsupportedFormat, "El paquete resultante supera 4 GB (ZIP64 no soportado).");
        var crc = Crc32.Compute(content);
        byte[] data;
        if (method == 8)
        {
            using var ms = new MemoryStream();
            using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true)) ds.Write(content);
            data = ms.ToArray();
        }
        else data = content;
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var isAscii = nameBytes.Length == name.Length;
        ushort flags = isAscii ? (ushort)0 : (ushort)0x800;

        Span<byte> lh = stackalloc byte[30];
        BinaryPrimitives.WriteUInt32LittleEndian(lh, SigLocal);
        BinaryPrimitives.WriteUInt16LittleEndian(lh[4..], 20);
        BinaryPrimitives.WriteUInt16LittleEndian(lh[6..], flags);
        BinaryPrimitives.WriteUInt16LittleEndian(lh[8..], method);
        BinaryPrimitives.WriteUInt16LittleEndian(lh[10..], time);
        BinaryPrimitives.WriteUInt16LittleEndian(lh[12..], date);
        BinaryPrimitives.WriteUInt32LittleEndian(lh[14..], crc);
        BinaryPrimitives.WriteUInt32LittleEndian(lh[18..], (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(lh[22..], (uint)content.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(lh[26..], (ushort)nameBytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(lh[28..], 0);
        dst.Write(lh);
        dst.Write(nameBytes);
        dst.Write(data);

        var ch = new byte[46];
        BinaryPrimitives.WriteUInt32LittleEndian(ch, SigCentral);
        var versionMadeBy = originalCentral != null ? BinaryPrimitives.ReadUInt16LittleEndian(originalCentral.AsSpan(4)) : (ushort)20;
        BinaryPrimitives.WriteUInt16LittleEndian(ch.AsSpan(4), versionMadeBy);
        BinaryPrimitives.WriteUInt16LittleEndian(ch.AsSpan(6), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(ch.AsSpan(8), flags);
        BinaryPrimitives.WriteUInt16LittleEndian(ch.AsSpan(10), method);
        BinaryPrimitives.WriteUInt16LittleEndian(ch.AsSpan(12), time);
        BinaryPrimitives.WriteUInt16LittleEndian(ch.AsSpan(14), date);
        BinaryPrimitives.WriteUInt32LittleEndian(ch.AsSpan(16), crc);
        BinaryPrimitives.WriteUInt32LittleEndian(ch.AsSpan(20), (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(ch.AsSpan(24), (uint)content.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(ch.AsSpan(28), (ushort)nameBytes.Length);
        if (originalCentral != null)
        {
            // Atributos internos/externos originales
            originalCentral.AsSpan(36, 6).CopyTo(ch.AsSpan(36));
        }
        BinaryPrimitives.WriteUInt32LittleEndian(ch.AsSpan(42), (uint)offset);
        central.Write(ch);
        central.Write(nameBytes);
    }

    private static (ushort time, ushort date) ToDosTime(DateTime dt)
    {
        var time = (ushort)((dt.Hour << 11) | (dt.Minute << 5) | (dt.Second / 2));
        var date = (ushort)(((dt.Year - 1980) << 9) | (dt.Month << 5) | dt.Day);
        return (time, date);
    }

    /// <summary>Flujo de solo lectura sobre un rango de otro flujo.</summary>
    private sealed class SubStream(Stream inner, long start, long length) : Stream
    {
        private long _pos;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = length - _pos;
            if (remaining <= 0) return 0;
            inner.Seek(start + _pos, SeekOrigin.Begin);
            var n = inner.Read(buffer, offset, (int)Math.Min(count, remaining));
            _pos += n;
            return n;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
