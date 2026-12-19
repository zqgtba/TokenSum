using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace TokenSum
{
    public class Tokens
    {
        public long input_tokens { get; set; }
        public long cached_input_tokens { get; set; }
        public long cache_write_input_tokens { get; set; }
        public long reasoning_output_tokens { get; set; }
        public long output_tokens { get; set; }
        public long total_tokens { get; set; }

        public static Tokens operator -(Tokens a, Tokens b)
        {
            return new Tokens {
                input_tokens = a.input_tokens - b.input_tokens,
                cached_input_tokens = a.cached_input_tokens - b.cached_input_tokens,
                cache_write_input_tokens = a.cache_write_input_tokens - b.cache_write_input_tokens,
                reasoning_output_tokens = a.reasoning_output_tokens - b.reasoning_output_tokens,
                output_tokens = a.output_tokens - b.output_tokens,
                total_tokens = a.total_tokens - b.total_tokens
            };
        }

        public void Add(Tokens t)
        {
            input_tokens += t.input_tokens;
            cached_input_tokens += t.cached_input_tokens;
            cache_write_input_tokens += t.cache_write_input_tokens;
            reasoning_output_tokens += t.reasoning_output_tokens;
            output_tokens += t.output_tokens;
            total_tokens += t.total_tokens;
        }
    }

    public class Record
    {
        public string timestamp { get; set; }
        public string type { get; set; }
        public Payload payload { get; set; }
        public class Payload
        {
            public string turn_id { get; set; }
            public string response_id { get; set; }
            public string model { get; set; }
            public string effort { get; set; }
            public Tokens usage { get; set; }
            public string type { get; set; }
            public Info info { get; set; }
            public Limits rate_limits { get; set; }
        }
        public class Info
        {
            public Tokens total_token_usage { get; set; }
            public Tokens last_token_usage { get; set; }
        }
        public class Limits
        {
            public string plan_type { get; set; }
            public string limit_id { get; set; }
            public Quota primary { get; set; }
            public Quota secondary { get; set; }
        }
        public class Quota
        {
            public double? used_percent { get; set; }
            public int? window_minutes { get; set; }
            public long? resets_at { get; set; }
        }
    }

    internal class Scanner
    {
        private class Log
        {
            public long Offset, Length;
            public DateTime Modified;
            public Tokens Last;
            public Record.Payload Context;
            public readonly Dictionary<string,Record.Payload> Turns = new Dictionary<string,Record.Payload>();
            public readonly Dictionary<string,List<Sample>> Waiting = new Dictionary<string,List<Sample>>();
            public Sample Pending;
            public readonly HashSet<string> Responses = new HashSet<string>();
            public int Errors;
            public readonly List<Sample> Samples = new List<Sample>();
        }

        private readonly Dictionary<string, Log> cache = new Dictionary<string, Log>(StringComparer.OrdinalIgnoreCase);
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly byte[] buffer = new byte[128 * 1024], line = new byte[64 * 1024];

        public Report Scan(string root, DateTimeOffset now)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int errors = 0;
            foreach (string name in new[] { "sessions", "archived_sessions" })
            {
                string folder = Path.Combine(root, name);
                if (!Directory.Exists(folder)) continue;
                try { paths.UnionWith(Directory.EnumerateFiles(folder, "*.jsonl", SearchOption.AllDirectories)); }
                catch (IOException) { errors++; }
                catch (UnauthorizedAccessException) { errors++; }
            }
            foreach (string old in cache.Keys.Except(paths, paths.Comparer).ToList()) cache.Remove(old);
            foreach (string path in paths)
            {
                try
                {
                    var file = new FileInfo(path);
                    Log log;
                    if (!cache.TryGetValue(path, out log) || file.Length < log.Length ||
                        (file.Length == log.Length && file.LastWriteTimeUtc != log.Modified))
                        cache[path] = log = new Log();
                    if (file.Length != log.Length)
                    {
                        Read(file, log);
                        log.Length = file.Length;
                        log.Modified = file.LastWriteTimeUtc;
                    }
                    errors += log.Errors;
                }
                catch (IOException) { errors++; }
                catch (UnauthorizedAccessException) { errors++; }
            }
            return new Report(cache.Values.SelectMany(f => f.Samples), now) { Errors = errors };
        }

        // Keep only complete JSONL lines. Never allocate strings for multi-MB image records.
        private void Read(FileInfo file, Log log)
        {
            using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, buffer.Length, FileOptions.SequentialScan))
            {
                stream.Position = log.Offset;
                int length = 0;
                while (stream.Position < file.Length)
                {
                    int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, file.Length - stream.Position));
                    if (n == 0) break;
                    int start = 0;
                    while (start < n)
                    {
                        int end = Array.IndexOf(buffer, (byte)10, start, n - start);
                        int part = (end < 0 ? n : end) - start;
                        if (length + part <= line.Length)
                            Buffer.BlockCopy(buffer, start, line, length, part);
                        length += part;
                        if (end < 0) break;
                        if (length <= line.Length) Parse(line, length, log);
                        start = end + 1;
                        log.Offset = stream.Position - n + start;
                        length = 0;
                    }
                }
            }
        }



        private void Parse(byte[] data, int length, Log log)
        {
            string head = Encoding.UTF8.GetString(data, 0, Math.Min(length, 320));
            if (!head.Contains("\"token_count\"") && !head.Contains("\"turn_context\"") &&
                !head.Contains("\"token_usage_record\"")) return;
            try
            {
                var r = json.Deserialize<Record>(Encoding.UTF8.GetString(data, 0, length).TrimStart('\uFEFF'));
                if (r == null || r.payload == null) return;
                var p = r.payload;
                if (r.type == "turn_context")
                {
                    log.Context = p;
                    if (!String.IsNullOrEmpty(p.turn_id))
                    {
                        log.Turns[p.turn_id] = p;
                        List<Sample> early;
                        if (log.Waiting.TryGetValue(p.turn_id, out early))
                        {
                            foreach (var item in early) item.Assign(item.Model == "未知" ? null : item.Model,p);
                            log.Waiting.Remove(p.turn_id);
                        }
                    }
                    return;
                }
                bool meter = r.type == "token_usage_record";
                if (!meter && (r.type != "event_msg" || p.type != "token_count")) return;
                var at = DateTimeOffset.Parse(r.timestamp);
                var ctx = log.Context;
                if (p.turn_id != null) log.Turns.TryGetValue(p.turn_id, out ctx);
                if (meter)
                {
                    if (p.usage == null || p.usage.total_tokens <= 0) return;
                    if (!String.IsNullOrEmpty(p.response_id) && !log.Responses.Add(p.response_id)) return;
                    log.Pending = new Sample(at, p.usage, p.model, ctx, p.response_id);
                    if (ctx == null && p.turn_id != null)
                    {
                        if (!log.Waiting.ContainsKey(p.turn_id)) log.Waiting[p.turn_id] = new List<Sample>();
                        log.Waiting[p.turn_id].Add(log.Pending);
                    }
                    log.Samples.Add(log.Pending);
                    return;
                }

                // A meter record carries the actual per-request usage. The following event
                // carries quota, but sometimes repeats the previous cumulative count.
                var info = p.info;
                var total = info == null ? null : info.total_token_usage;
                Tokens delta = null;
                if (total != null)
                {
                    if (log.Last == null || total.total_tokens < log.Last.total_tokens)
                        delta = info.last_token_usage ?? total;
                    else if (total.total_tokens > log.Last.total_tokens)
                        delta = total - log.Last;
                    log.Last = total;
                }
                else if (info != null) delta = info.last_token_usage;

                var limits = p.rate_limits;
                Record.Quota q = null;
                if (limits != null && (String.IsNullOrEmpty(limits.limit_id) || limits.limit_id == "codex"))
                    q = new[] { limits.primary, limits.secondary }.FirstOrDefault(x =>
                        x != null && x.window_minutes == 300 && x.resets_at.HasValue &&
                        x.used_percent >= 0 && x.used_percent <= 100);
                Sample s = log.Pending;
                // Tool calls can take tens of minutes before the quota event is written.
                if (s != null && delta != null && info.last_token_usage != null &&
                    info.last_token_usage.total_tokens != s.Count.total_tokens)
                    log.Pending = s = null;
                if (s == null && delta != null && delta.total_tokens > 0)
                {
                    s = new Sample(at, delta, null, ctx, null);
                    log.Samples.Add(s);
                }
                if (q == null)
                {
                    if (delta != null) log.Pending = null;
                    return;
                }
                if (s == null)
                {
                    s = new Sample(at, new Tokens(), null, ctx, null);
                    log.Samples.Add(s);
                }
                log.Pending = null;
                s.Time = at;
                s.Reset = DateTimeOffset.FromUnixTimeSeconds(q.resets_at.Value);
                s.Percent = (decimal)q.used_percent.Value;
                s.Plan = (limits.plan_type ?? "未知").ToUpperInvariant();
            }
            catch (ArgumentException) { log.Errors++; }
            catch (InvalidOperationException) { log.Errors++; }
            catch (FormatException) { log.Errors++; }
            catch (OverflowException) { log.Errors++; }
        }
    }
}
