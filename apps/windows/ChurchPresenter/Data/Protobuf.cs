using System.Buffers.Binary;
using System.Text;

namespace ChurchPresenter.Data;

/// <summary>
/// The fields of one message in the Protocol Buffers format, by their numbers. A field that the file does not have gives the usual value: 0, false, an
/// empty text or an empty message. The file is not trusted: one that is cut or damaged gives an <see cref="InvalidDataException"/>.
/// </summary>
sealed class ProtoMessage
{
    internal static readonly ProtoMessage Empty = new(default);
    readonly Dictionary<int, List<(ulong Number, ReadOnlyMemory<byte> Bytes)>> _fields = [];

    public ProtoMessage(ReadOnlyMemory<byte> data)
    {
        int at = 0;
        var all = data.Span;
        while (at < all.Length)
        {
            ulong key = Varint(all, ref at);
            int field = (int)(key >> 3);
            if (field == 0) throw Damaged();
            (ulong, ReadOnlyMemory<byte>) value;
            switch (key & 7)
            {
                case 0: value = (Varint(all, ref at), default); break;
                case 1: value = (BinaryPrimitives.ReadUInt64LittleEndian(Take(all, ref at, 8)), default); break;
                case 5: value = (BinaryPrimitives.ReadUInt32LittleEndian(Take(all, ref at, 4)), default); break;
                case 2:
                    ulong length = Varint(all, ref at);
                    if (length > (ulong)(all.Length - at)) throw Damaged();
                    value = (0, data.Slice(at, (int)length));
                    at += (int)length;
                    break;
                default: throw Damaged();
            }
            if (!_fields.TryGetValue(field, out var list)) _fields[field] = list = [];
            list.Add(value);
        }
    }

    static InvalidDataException Damaged() => new("The data is damaged.");

    static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> all, ref int at, int count)
    {
        if (count > all.Length - at) throw Damaged();
        at += count;
        return all.Slice(at - count, count);
    }

    static ulong Varint(ReadOnlySpan<byte> all, ref int at)
    {
        ulong value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            byte b = Take(all, ref at, 1)[0];
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return value;
        }
        throw Damaged();
    }

    public bool Has(int field) => _fields.ContainsKey(field);
    // The last one counts when a field is there twice.
    (ulong Number, ReadOnlyMemory<byte> Bytes) Last(int field) => _fields.TryGetValue(field, out var list) ? list[^1] : default;
    public int Int(int field) => (int)Last(field).Number;
    public bool Bool(int field) => Last(field).Number != 0;
    public double Double(int field) => BitConverter.UInt64BitsToDouble(Last(field).Number) is var v && double.IsFinite(v) ? v : 0;
    public float Float(int field) => BitConverter.UInt32BitsToSingle((uint)Last(field).Number) is var v && float.IsFinite(v) ? v : 0;
    public byte[] Bytes(int field) => Last(field).Bytes.ToArray();
    public string Text(int field) => Encoding.UTF8.GetString(Last(field).Bytes.Span);
    public ProtoMessage Message(int field) => Has(field) ? new(Last(field).Bytes) : Empty;
    public IEnumerable<ProtoMessage> All(int field) => _fields.TryGetValue(field, out var list) ? list.Select(f => new ProtoMessage(f.Bytes)) : [];
}
