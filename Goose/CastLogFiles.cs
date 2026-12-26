using System.Globalization;

namespace Goose
{
    internal class CastLogFiles
    {
        private static readonly NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();
        // The name is matched by a rule in NLog.config, which routes it to casts-<UTC date>.log.
        private static readonly NLog.Logger castLog = NLog.LogManager.GetLogger("CastWatch");

        internal const int RetentionDays = 14;
        internal const long MaxBytesPerDay = 80L * 1024 * 1024;

        private readonly Func<string> directory;
        private readonly Action<string> sink;
        private DateTime cleanedOn;
        private DateTime cappedOn;

        internal CastLogFiles(Func<string>? directory = null, Action<string>? sink = null)
        {
            this.directory = directory ?? (() => Paths.ResolveData("Logs"));
            this.sink = sink ?? (line => castLog.Info(line));
        }

        internal static string FileName(DateTime utc) =>
            "casts-" + utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log";

        internal virtual void Write(string line, DateTime utcNow)
        {
            if (this.cappedOn == utcNow.Date) return;

            var file = new FileInfo(Path.Combine(this.directory(), FileName(utcNow)));
            if (file.Exists && file.Length >= MaxBytesPerDay)
            {
                this.cappedOn = utcNow.Date;
                log.Warn("Cast watch log reached {0} bytes; dropping casts until tomorrow (UTC).", MaxBytesPerDay);
                return;
            }

            this.sink(line);
        }

        internal void DeleteExpired(DateTime utcNow)
        {
            if (this.cleanedOn == utcNow.Date) return;
            this.cleanedOn = utcNow.Date;

            try
            {
                if (!Directory.Exists(this.directory())) return;
                foreach (string path in Directory.GetFiles(this.directory(), "casts-*.log"))
                {
                    string date = Path.GetFileNameWithoutExtension(path)["casts-".Length..];
                    if (DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) &&
                        day < utcNow.Date.AddDays(-RetentionDays))
                        File.Delete(path);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Error(e, "Failed to delete expired cast watch logs.");
            }
        }
    }
}
