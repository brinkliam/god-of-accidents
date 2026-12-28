using System;
using System.Collections.Generic;
using System.Text;

namespace GOA.Sim
{
    /// <summary>
    /// Marks a field that is worked out again when it is needed, so it is not part of a saved world. Every other field
    /// must be written by World.Snapshot (the snapshot tests compare them all).
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class CacheAttribute : Attribute { }

    /// <summary>
    /// Compact binary reader and writer in one. Every method takes the current value and returns the value to keep
    /// (the same one when writing, the stored one when reading), so each class describes its fields once and the two
    /// directions can never disagree: <c>c.wealth = a.I(c.wealth);</c>
    /// </summary>
    public sealed class Archive
    {
        public readonly bool Writing;
        /// <summary>Format version of the data being read (the current one when writing). Gate newer fields on it.</summary>
        public int Version;

        byte[] _buf;
        int _pos;
        readonly int _end;
        readonly Dictionary<string, int> _known = new Dictionary<string, int>();
        readonly List<string> _strings = new List<string>();

        public Archive() { Writing = true; _buf = new byte[64 * 1024]; }

        /// <summary>Read what ToArray wrote. Throws FormatException at once if even one byte is damaged or missing.</summary>
        public Archive(byte[] data)
        {
            _buf = data ?? Array.Empty<byte>();
            _end = _buf.Length - 4;
            if (_end < 0) throw new FormatException("The saved world is empty.");
            uint sum = Checksum(_buf, _end);
            for (int i = 0; i < 4; i++) if (_buf[_end + i] != (byte)(sum >> (8 * i))) throw new FormatException("The saved world is damaged.");
        }

        public byte[] ToArray()
        {
            var r = new byte[_pos + 4];
            Buffer.BlockCopy(_buf, 0, r, 0, _pos);
            uint sum = Checksum(_buf, _pos);
            for (int i = 0; i < 4; i++) r[_pos + i] = (byte)(sum >> (8 * i));
            return r;
        }

        static uint Checksum(byte[] data, int n)
        {
            uint h = 2166136261;
            for (int i = 0; i < n; i++) h = (h ^ data[i]) * 16777619;
            return h;
        }

        public bool AtEnd => _pos == _end;

        void Need(int n) { if (_pos + n > _buf.Length) Array.Resize(ref _buf, Math.Max(_buf.Length * 2, _pos + n)); }

        byte Next()
        {
            if (_pos >= _end) throw new FormatException("The saved world ends too soon.");
            return _buf[_pos++];
        }

        void WriteU(ulong v)
        {
            Need(10);
            while (v >= 0x80) { _buf[_pos++] = (byte)(v | 0x80); v >>= 7; }
            _buf[_pos++] = (byte)v;
        }

        ulong ReadU()
        {
            ulong v = 0; int shift = 0;
            while (true)
            {
                byte b = Next();
                v |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return v;
                shift += 7;
                if (shift > 63) throw new FormatException("Bad number in the saved world.");
            }
        }

        public ulong U(ulong v) { if (Writing) { WriteU(v); return v; } return ReadU(); }

        public long L(long v)
        {
            if (Writing) { WriteU((ulong)((v << 1) ^ (v >> 63))); return v; }   // small negatives (-1 = none) stay one byte
            ulong u = ReadU();
            return (long)(u >> 1) ^ -(long)(u & 1);
        }

        public int I(int v) => (int)L(v);

        public bool B(bool v)
        {
            if (Writing) { Need(1); _buf[_pos++] = v ? (byte)1 : (byte)0; return v; }
            return Next() != 0;
        }

        /// <summary>Exact: a restored world must carry on bit for bit like the one that was saved.</summary>
        public float F(float v)
        {
            if (Writing)
            {
                Need(4);
                int n = BitConverter.SingleToInt32Bits(v);
                _buf[_pos++] = (byte)n; _buf[_pos++] = (byte)(n >> 8); _buf[_pos++] = (byte)(n >> 16); _buf[_pos++] = (byte)(n >> 24);
                return v;
            }
            int r = Next(); r |= Next() << 8; r |= Next() << 16; r |= Next() << 24;
            return BitConverter.Int32BitsToSingle(r);
        }

        public Vec2 V(Vec2 v) { float x = F(v.x); float z = F(v.z); return new Vec2(x, z); }

        /// <summary>Text, stored once each: names and stock phrases repeat all through a history.</summary>
        public string S(string v)
        {
            if (Writing)
            {
                if (v == null) { WriteU(0); return null; }
                if (_known.TryGetValue(v, out int k)) { WriteU((ulong)k + 2); return v; }
                WriteU(1);
                int n = Encoding.UTF8.GetByteCount(v);
                WriteU((ulong)n);
                Need(n);
                Encoding.UTF8.GetBytes(v, 0, v.Length, _buf, _pos);
                _pos += n;
                _known[v] = _known.Count;
                return v;
            }
            ulong tag = ReadU();
            if (tag == 0) return null;
            if (tag >= 2)
            {
                if (tag - 2 >= (ulong)_strings.Count) throw new FormatException("Bad text in the saved world.");
                return _strings[(int)(tag - 2)];
            }
            int len = Count(0);
            var s = Encoding.UTF8.GetString(_buf, _pos, len);
            _pos += len;
            _strings.Add(s);
            return s;
        }

        /// <summary>The size of a list that follows. Checked against what is left, so a damaged file cannot ask for gigabytes.</summary>
        public int Count(int v)
        {
            if (Writing) { WriteU((ulong)v); return v; }
            ulong n = ReadU();
            if (n > (ulong)(_end - _pos)) throw new FormatException("Bad count in the saved world.");
            return (int)n;
        }

        static readonly int[] NoInts = Array.Empty<int>();
        public int[] Ints(int[] v)
        {
            int n = Count(v?.Length ?? 0);
            if (!Writing) v = n == 0 ? NoInts : new int[n];
            for (int i = 0; i < n; i++) v[i] = I(v[i]);
            return v;
        }

        public void List<T>(List<T> list, Func<T, T> each)
        {
            int n = Count(list.Count);
            if (Writing) { for (int i = 0; i < n; i++) each(list[i]); return; }
            list.Clear();
            for (int i = 0; i < n; i++) list.Add(each(default));
        }

        public void Map<K, T>(Dictionary<K, T> map, Func<K, K> key, Func<T, T> value)
        {
            int n = Count(map.Count);
            // written and restored in the same order: the rules walk some of these in order
            if (Writing) { foreach (var kv in map) { key(kv.Key); value(kv.Value); } return; }
            map.Clear();
            for (int i = 0; i < n; i++) { var k = key(default); map[k] = value(default); }
        }

        public void Set<T>(HashSet<T> set, Func<T, T> each)
        {
            int n = Count(set.Count);
            if (Writing) { foreach (var x in set) each(x); return; }
            set.Clear();
            for (int i = 0; i < n; i++) set.Add(each(default));
        }

        /// <summary>An object that may be absent.</summary>
        public T Maybe<T>(T v, Func<T, T> each) where T : class
        {
            bool has = B(v != null);
            return has ? each(v) : null;
        }

        /// <summary>A marker between sections: a mismatch means the data is damaged or the two sides disagree.</summary>
        public void Mark(int code)
        {
            if (I(code) != code) throw new FormatException("The saved world is damaged near section " + code + ".");
        }
    }
}
