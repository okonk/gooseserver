using System.Text;

namespace Goose.Lighting
{
    // Map trailer layout (client MapCodec): "GSEC", then sections of char[4] tag, Int32 length, payload.
    // LGHT v1 payload: Int16 version, UInt8 groupCount, groupCount × (UInt8 len, ASCII name), then lights.
    public static class MapSectionReader
    {
        private const string Magic = "GSEC";
        private const string LightsTag = "LGHT";
        private const short LightsVersion = 1;

        public static IReadOnlyList<string> ReadLightGroups(byte[] trailer)
        {
            if (trailer.Length < 4 || Encoding.ASCII.GetString(trailer, 0, 4) != Magic)
            {
                return [];
            }

            int offset = 4;
            while (offset + 8 <= trailer.Length)
            {
                string tag = Encoding.ASCII.GetString(trailer, offset, 4);
                int length = BitConverter.ToInt32(trailer, offset + 4);
                offset += 8;
                if (length < 0 || length > trailer.Length - offset)
                {
                    throw new InvalidDataException($"map section {tag} has bad length {length}");
                }

                if (tag == LightsTag)
                {
                    return ReadGroupNames(trailer.AsSpan(offset, length));
                }

                offset += length;
            }

            return [];
        }

        private static IReadOnlyList<string> ReadGroupNames(ReadOnlySpan<byte> payload)
        {
            if (payload.Length < 3 || BitConverter.ToInt16(payload) != LightsVersion)
            {
                return [];
            }

            int count = payload[2];
            int offset = 3;
            var names = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                if (offset >= payload.Length || offset + 1 + payload[offset] > payload.Length)
                {
                    throw new InvalidDataException("map LGHT group names are truncated");
                }

                int length = payload[offset];
                names.Add(Encoding.ASCII.GetString(payload.Slice(offset + 1, length)));
                offset += 1 + length;
            }

            return names;
        }
    }
}
