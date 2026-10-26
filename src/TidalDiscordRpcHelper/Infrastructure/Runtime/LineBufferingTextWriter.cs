using System.Text;

public sealed class LineBufferingTextWriter : TextWriter
{
    private readonly object _gate = new();
    private readonly Action<string> _onLine;
    private readonly TextWriter? _secondaryWriter;
    private readonly StringBuilder _buffer = new();

    public LineBufferingTextWriter(Action<string> onLine, TextWriter? secondaryWriter = null)
    {
        _onLine = onLine;
        _secondaryWriter = secondaryWriter;
    }

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value)
    {
        lock (_gate)
        {
            _secondaryWriter?.Write(value);

            if (value == '\r')
            {
                return;
            }

            if (value == '\n')
            {
                FlushBuffer();
                return;
            }

            _buffer.Append(value);
        }
    }

    public override void Write(string? value)
    {
        if (value is null)
        {
            return;
        }

        lock (_gate)
        {
            foreach (var character in value)
            {
                Write(character);
            }
        }
    }

    public override void WriteLine(string? value)
    {
        lock (_gate)
        {
            Write(value);
            Write('\n');
        }
    }

    public override void Flush()
    {
        lock (_gate)
        {
            _secondaryWriter?.Flush();
            FlushBuffer();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Flush();
        }

        base.Dispose(disposing);
    }

    private void FlushBuffer()
    {
        if (_buffer.Length == 0)
        {
            return;
        }

        var line = _buffer.ToString();
        _buffer.Clear();
        _onLine(line);
    }
}
