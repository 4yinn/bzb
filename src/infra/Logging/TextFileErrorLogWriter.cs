using System.Globalization;
using System.Text;
using Bzb.Application.Configuration;
using Bzb.Domain.Abstractions;
using Bzb.Domain.Models;

namespace Bzb.Infra.Logging;

internal sealed class TextFileErrorLogWriter : IErrorLogWriter, IDisposable
{
    private const string FilePrefix = "bzb-";
    private const string FileExtension = ".txt";

    private readonly IAppPathResolver _pathResolver;
    private readonly LoggingConfiguration _loggingConfiguration;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private DateOnly? _lastCleanupDateLocal;
    private bool _disposed;

    public TextFileErrorLogWriter(
        IAppPathResolver pathResolver,
        LoggingConfiguration loggingConfiguration,
        TimeProvider timeProvider)
    {
        _pathResolver = pathResolver ?? throw new ArgumentNullException(nameof(pathResolver));
        _loggingConfiguration = loggingConfiguration ?? throw new ArgumentNullException(nameof(loggingConfiguration));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task WriteAsync(ErrorLogEntry entry, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(entry);

        string logDirectory = _pathResolver.ResolveLogDirectory(_loggingConfiguration.CustomLogDirectory);
        DateTimeOffset localTime = entry.OccurredAt.ToLocalTime();
        string dateStamp = localTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string filePath = Path.Combine(logDirectory, $"{FilePrefix}{dateStamp}{FileExtension}");
        string formattedEntry = FormatEntry(entry, localTime);

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(logDirectory);
            await File.AppendAllTextAsync(filePath, formattedEntry, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

            CleanupExpiredFilesIfNeeded(logDirectory);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private void CleanupExpiredFilesIfNeeded(string logDirectory)
    {
        DateOnly todayLocal = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        if (_lastCleanupDateLocal == todayLocal)
        {
            return;
        }

        _lastCleanupDateLocal = todayLocal;
        DateOnly cutoffDate = todayLocal.AddDays(-_loggingConfiguration.MaxRetentionDays);

        foreach (string filePath in Directory.EnumerateFiles(logDirectory, $"{FilePrefix}*{FileExtension}"))
        {
            string fileName = Path.GetFileNameWithoutExtension(filePath);
            if (!fileName.StartsWith(FilePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<char> datePart = fileName.AsSpan(FilePrefix.Length);
            if (DateOnly.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly fileDate) &&
                fileDate < cutoffDate)
            {
                try
                {
                    File.Delete(filePath);
                }
                catch
                {
                    // Ignora falha pontual na limpeza de arquivo antigo sem interromper o log atual.
                }
            }
        }
    }

    private static string FormatEntry(ErrorLogEntry entry, DateTimeOffset localTime)
    {
        StringBuilder sb = new(256);
        sb.AppendLine("============================================================");
        sb.Append("Data/Hora      : ").AppendLine(localTime.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
        sb.Append("Origem         : ").AppendLine(entry.Source);
        sb.Append("Operação       : ").AppendLine(entry.Operation);

        if (entry.DeviceContext is not null)
        {
            sb.Append("Dispositivo    : ").AppendLine(entry.DeviceContext);
        }

        sb.Append("Mensagem       : ").AppendLine(entry.Message);

        if (entry.ExceptionType is not null)
        {
            sb.Append("Exceção        : ").AppendLine(entry.ExceptionType);
        }

        if (entry.StackTrace is not null)
        {
            sb.AppendLine("Detalhes       :");
            sb.AppendLine(entry.StackTrace);
        }

        sb.AppendLine("============================================================");
        return sb.ToString();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _writeLock.Dispose();
        _disposed = true;
    }
}
