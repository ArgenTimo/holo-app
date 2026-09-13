using System;
using System.Text;

namespace Holostudio.Avatar.Core.Serialization
{
    /// <summary>Canonical string output (03 §3.3.1a, row "Writing strings").</summary>
    public static class JsonWriter
    {
        private const string Hex = "0123456789abcdef";

        public static void AppendString(StringBuilder builder, string value)
        {
            if (builder == null) throw new ArgumentNullException(nameof(builder));
            if (value == null) throw new ArgumentNullException(nameof(value));

            builder.Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            builder.Append("\\u00").Append(Hex[c >> 4]).Append(Hex[c & 0xF]);
                        else
                            builder.Append(c);
                        break;
                }
            }

            builder.Append('"');
        }
    }
}
