using System.Text;

namespace RushOrder.Desktop.Core.Printing;

public enum TextAlign { Left, Center, Right }

public enum TextSize { Normal, Tall, Big }

/// <summary>Writes the bytes a thermal printer understands (ESC/POS), in code page 858: Latin
/// letters and the euro sign.</summary>
public sealed class EscPosBuilder
{
    private const byte Esc = 0x1B;
    private const byte Gs = 0x1D;
    private const byte LineFeed = 0x0A;
    private const byte CodePage858 = 19;

    private static readonly Encoding Latin = CodePagesEncodingProvider.Instance.GetEncoding(
        858, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback)!;

    private readonly List<byte> _bytes = [Esc, (byte)'@', Esc, (byte)'t', CodePage858];
    private readonly int _columns;
    private TextSize _size;

    public EscPosBuilder(int columns) => _columns = columns;

    // Big letters are twice as wide.
    private int Width => _size == TextSize.Big ? _columns / 2 : _columns;

    public EscPosBuilder Align(TextAlign align) => Raw(Esc, (byte)'a', (byte)align);

    public EscPosBuilder Bold(bool on) => Raw(Esc, (byte)'E', on ? (byte)1 : (byte)0);

    public EscPosBuilder Size(TextSize size)
    {
        _size = size;
        return Raw(Gs, (byte)'!', size switch { TextSize.Big => 0x11, TextSize.Tall => 0x01, _ => 0x00 });
    }

    /// <summary>Text broken between words into as many lines as it takes.</summary>
    /// <param name="start">Spaces before the first line.</param>
    /// <param name="indent">Spaces before the others.</param>
    public EscPosBuilder Line(string text, int start = 0, int indent = 0)
    {
        var lead = start;
        foreach (var line in Wrap(Printable(text), Width - start, Width - indent))
        {
            Write(new string(' ', lead) + line);
            lead = indent;
        }
        return this;
    }

    /// <summary>One text at each edge. A long left one takes more lines; the right one goes on the last.</summary>
    /// <param name="indent">Spaces before the lines after the first.</param>
    public EscPosBuilder Pair(string left, string right, int indent = 0)
    {
        var end = Printable(right);
        var room = Width - end.Length - 1;
        var lines = Wrap(Printable(left), room, room - indent).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = i == 0 ? lines[i] : new string(' ', indent) + lines[i];
            Write(i < lines.Count - 1 ? line : line.PadRight(Width - end.Length) + end);
        }
        return this;
    }

    public EscPosBuilder Rule()
    {
        Write(new string('-', Width));
        return this;
    }

    public EscPosBuilder Feed(int lines = 1) => Raw(Esc, (byte)'d', (byte)lines);

    /// <summary>Feeds the paper past the blade and cuts it.</summary>
    public EscPosBuilder Cut() => Feed(4).Raw(Gs, (byte)'V', 66, 0);

    public byte[] ToArray() => [.. _bytes];

    private EscPosBuilder Raw(params byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    private void Write(string line)
    {
        _bytes.AddRange(Latin.GetBytes(line));
        _bytes.Add(LineFeed);
    }

    /// <summary>What the code page has no letter for, in letters it has. Control characters go:
    /// a guest's note must not be able to command the printer.</summary>
    private static string Printable(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC))
        {
            switch (c)
            {
                case ' ' or ' ' or '\n' or '\t': plain.Append(' '); break;
                case '–' or '—' or '−': plain.Append('-'); break;
                case '‘' or '’': plain.Append('\''); break;
                case '“' or '”': plain.Append('"'); break;
                case '…': plain.Append("..."); break;
                default:
                    if (!char.IsControl(c)) plain.Append(c);
                    break;
            }
        }
        return plain.ToString();
    }

    private static IEnumerable<string> Wrap(string text, int firstWidth, int otherWidth)
    {
        var line = new StringBuilder();
        var room = firstWidth;
        foreach (var each in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var word = each;
            while (true)
            {
                var needed = line.Length == 0 ? word.Length : line.Length + 1 + word.Length;
                if (needed <= room)
                {
                    if (line.Length > 0) line.Append(' ');
                    line.Append(word);
                    break;
                }
                if (line.Length > 0)
                {
                    yield return line.ToString();
                    line.Clear();
                }
                else
                {
                    // Longer than the paper on its own.
                    yield return word[..room];
                    word = word[room..];
                }
                room = otherWidth;
            }
        }
        yield return line.ToString();
    }
}
