using System.Text;

namespace WF2AmpBridge;

internal sealed class StandardIoCapture : IDisposable
{
    private readonly StreamReader _inputReader;
    private readonly StreamWriter _outputWriter;
    private readonly StreamWriter _errorWriter;

    public TextReader Input => _inputReader;
    public TextWriter Output => _outputWriter;
    public TextWriter Error => _errorWriter;

    private StandardIoCapture(StreamReader inputReader, StreamWriter outputWriter, StreamWriter errorWriter)
    {
        _inputReader = inputReader;
        _outputWriter = outputWriter;
        _errorWriter = errorWriter;
    }

    public static StandardIoCapture Capture()
    {
        var inputStream = Console.OpenStandardInput();
        var outputStream = Console.OpenStandardOutput();
        var errorStream = Console.OpenStandardError();

        var inputReader = new StreamReader(
            inputStream,
            Console.InputEncoding,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 4096,
            leaveOpen: false);

        var outputWriter = new StreamWriter(
            outputStream,
            Console.OutputEncoding,
            bufferSize: 4096,
            leaveOpen: false)
        {
            AutoFlush = true
        };

        var errorWriter = new StreamWriter(
            errorStream,
            Console.OutputEncoding,
            bufferSize: 4096,
            leaveOpen: false)
        {
            AutoFlush = true
        };

        return new StandardIoCapture(inputReader, outputWriter, errorWriter);
    }

    public void Dispose()
    {
        _inputReader.Dispose();
        _outputWriter.Dispose();
        _errorWriter.Dispose();
    }
}
