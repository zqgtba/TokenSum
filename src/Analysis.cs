using System;
using System.Collections.Generic;
using System.Linq;

namespace TokenSum
{
    // OpenAI Standard USD per million tokens, checked 2026-12-19.
    // https://developers.openai.com/api/docs/pricing
    internal class Rate
    {
        public string Model;
        public decimal Input, Read, Write, Output;
        public Rate(string name, decimal input, decimal read, decimal write, decimal output)
        {
            Model=name; Input=input; Read=read; Write=write; Output=output;
        }
        public static readonly Rate[] List = {
            new Rate("gpt-6.3-astra",8,.4m,10,40), new Rate("gpt-6.2-astra",8,.4m,10,40),
            new Rate("gpt-6.2-sol",2,.1m,2.5m,10), new Rate("gpt-6.1-sol",2,.1m,2.5m,10),
            new Rate("gpt-6.1-terra",1,.05m,1.25m,5), new Rate("gpt-6-luna",.1m,.01m,.125m,.5m),
            new Rate("gpt-6-astra",10,1,12.5m,50), new Rate("gpt-6-sol",2,.2m,2.5m,10),
            new Rate("gpt-5.6-sol",5,.5m,6.25m,30), new Rate("gpt-5.6-terra",2,.2m,2.5m,12),
            new Rate("gpt-5.6-luna",.2m,.02m,.25m,1.2m)
        };
        public static Rate Lookup(string name)
        {
            return List.FirstOrDefault(x => name == x.Model ||
                (name.StartsWith(x.Model + "-", StringComparison.Ordinal) &&
                DateSuffix(name.Substring(x.Model.Length + 1))));
        }
        private static bool DateSuffix(string s)
        {
            DateTime date;
            return DateTime.TryParseExact(s,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,out date);
        }
        public decimal? Cost(Tokens t)
        {
            long regular = t.input_tokens - t.cached_input_tokens - t.cache_write_input_tokens;
            if (regular < 0 || t.cached_input_tokens < 0 || t.cache_write_input_tokens < 0 ||
                t.output_tokens < 0 || t.total_tokens != t.input_tokens + t.output_tokens) return null;
            return (regular * Input + t.cache_write_input_tokens * Write) * (t.input_tokens > 272000 ? 2 : 1) / 1000000m
                + ReadCost(t) + OutputCost(t);
        }
        public decimal ReadCost(Tokens t) { return t.cached_input_tokens * Read * (t.input_tokens > 272000 ? 2 : 1) / 1000000m; }
        public decimal OutputCost(Tokens t) { return t.output_tokens * Output * (t.input_tokens > 272000 ? 1.5m : 1m) / 1000000m; }
    }

    internal class Sample
    {
        public DateTimeOffset Time, Reset;
        public string Plan = "未知", Model, Effort, Id;
        public bool FromContext;
        public decimal Percent;
        public Tokens Count;
        public decimal? Cost;
        public decimal ReadCost, OutputCost;
        public bool HasQuota { get { return Reset != default(DateTimeOffset); } }

        public Sample(DateTimeOffset at, Tokens count, string model, Record.Payload context, string id)
        {
            Time = at; Count = count; Id = id;
            Assign(model, context);
        }
        public void Assign(string model, Record.Payload context)
        {
            FromContext = String.IsNullOrEmpty(model) && context != null && !String.IsNullOrEmpty(context.model);
            Model = FromContext ? context.model : String.IsNullOrEmpty(model) ? "未知" : model;
            Effort = context == null || String.IsNullOrEmpty(context.effort) ? "未知" : context.effort;
            var rate = Rate.Lookup(Model);
            Cost = rate == null || Count.total_tokens == 0 ? null : rate.Cost(Count);
            if (Cost.HasValue) { ReadCost=rate.ReadCost(Count); OutputCost=rate.OutputCost(Count); }
        }

        public string Key(int mode)
        {
            return mode == 1 ? Model : mode == 2 ? Effort : Model + "  /  " + Effort;
        }
    }

    internal class Summary
    {
        public Tokens Sum = new Tokens();
        public int Requests, Inferred, LongRequests;
        public long Priced;
        public decimal Dollars, ReadCost, OutputCost;
        public decimal? Cost { get { return Priced > 0 ? (decimal?)Dollars : null; } }
        public decimal Coverage { get { return Sum.total_tokens > 0 ? 100m*Priced/Sum.total_tokens : 0; } }
        public void Add(Sample s)
        {
            if (s.Count.total_tokens <= 0) return;
            Sum.Add(s.Count);
            Requests++;
            if (s.FromContext) Inferred++;
            if (s.Count.input_tokens > 272000) LongRequests++;
            if (!s.Cost.HasValue) return;
            Dollars += s.Cost.Value;
            ReadCost += s.ReadCost;
            OutputCost += s.OutputCost;
            Priced += s.Count.total_tokens;
        }
        public Summary() {}
        public Summary(IEnumerable<Sample> samples) { foreach (var s in samples) Add(s); }
    }

    internal class Period
    {
        public readonly List<Sample> Data = new List<Sample>();
        public Summary Total = new Summary(), Basis = new Summary();
        public Sample First { get { return Data[0]; } }
        public Sample Latest { get { return Data[Data.Count-1]; } }
        public decimal Start { get { return First.Percent <= 1 ? 0 : First.Percent; } }
        public decimal Points { get { return Latest.Percent - Start; } }
        public decimal? Full { get { return Points > 0 ? Basis.Cost * 100 / Points : null; } }
        public decimal? Tokens100 { get { return Points > 0 && Basis.Sum.total_tokens > 0 ?
            (decimal?)Basis.Sum.total_tokens * 100 / Points : null; } }
        public void Add(Sample s)
        {
            Data.Add(s); Total.Add(s);
            if (Data.Count > 1 || Start == 0) Basis.Add(s);
        }
    }

    internal class Comparison
    {
        public string Plan, Group;
        public int Runs;
        public decimal Points;
        public Summary Basis = new Summary();
        public decimal? PerPoint { get { return Points > 0 ? (decimal?)Basis.Sum.total_tokens / Points : null; } }
        public decimal? Full { get { return Points > 0 ? Basis.Cost * 100 / Points : null; } }
    }

    internal class Report
    {
        public readonly List<Sample> All = new List<Sample>();
        public readonly List<Period> Periods;
        public Period Current;
        public int Errors;
        public DateTimeOffset Now;
        public Report(IEnumerable<Sample> samples, DateTimeOffset now)
        {
            Now = now;
            var seen = new HashSet<string>();
            var groups = new List<Period>();
            foreach (var s in samples.OrderBy(x => x.Time))
            {
                if (!String.IsNullOrEmpty(s.Id) && !seen.Add(s.Id)) continue;
                if (s.Count.total_tokens > 0) All.Add(s);
                if (!s.HasQuota) continue;
                var g = groups.LastOrDefault(w => w.First.Plan == s.Plan &&
                    Math.Abs((w.First.Reset - s.Reset).TotalSeconds) <= 20);
                if (g == null) groups.Add(g = new Period());
                g.Add(s);
            }
            Periods = groups.Where(x => x.Total.Requests > 0).OrderByDescending(x => x.Latest.Time).ToList();
            if (Periods.Count > 0 && Periods[0].Latest.Reset > now) Current = Periods[0];
        }

        public IEnumerable<Sample> Range(int index)
        {
            if (index == 0) return Current == null ? Enumerable.Empty<Sample>() :
                Current.Data.Where(x => x.Count.total_tokens > 0);
            if (index == 3) return All;
            DateTime date = Now.LocalDateTime.Date;
            return All.Where(x => x.Time.LocalDateTime.Date >= date.AddDays(index == 1 ? 0 : -6)
                && x.Time.LocalDateTime.Date <= date);
        }

        // Pool amounts and percentage points, never average individual ratios.
        // A run following a switch starts with a fresh baseline measurement.
        public IEnumerable<Comparison> Compare(int mode)
        {
            var rows = new Dictionary<Tuple<string,string>, Comparison>();
            foreach (var w in Periods)
            {
                if (w.First.Plan == "未知") continue;
                var samples = w.Data.Where(s => s.Count.total_tokens > 0).ToList();
                decimal peak = w.Start;
                for (int i = 0; i < samples.Count;)
                {
                    var first = samples[i];
                    var key = Tuple.Create(first.Plan, first.Key(mode));
                    Comparison row;
                    if (!rows.TryGetValue(key, out row))
                        rows[key] = row = new Comparison { Plan=key.Item1, Group=key.Item2 };
                    int end = i+1;
                    while (end < samples.Count && samples[end].Key(mode) == key.Item2) end++;
                    bool includeFirst = i == 0 && first == w.First && w.Start == 0;
                    decimal baseline = includeFirst ? 0 : Math.Max(peak, first.Percent);
                    decimal points = samples[end-1].Percent - baseline;
                    if (points >= 5 && end-i >= 3 && first.Model != "未知" &&
                        (mode == 1 || first.Effort != "未知"))
                    {
                        row.Runs++;
                        row.Points += points;
                        for (int j = includeFirst ? i : i+1; j < end; j++) row.Basis.Add(samples[j]);
                    }
                    for (int k=i;k<end;k++) peak=Math.Max(peak,samples[k].Percent);
                    i = end;
                }
            }
            return rows.Values.OrderByDescending(x=> x.Plan).ThenByDescending(x=>x.Points).ThenBy(x=>x.Group);
        }

        public List<Period> History(string plan)
        {
            return Periods.Where(x => x != Current && x.Latest.Reset <= Now && x.Latest.Plan == plan &&
                x.Points >= 20 && x.Basis.Coverage >= 90 && x.Full.HasValue).Take(10).ToList();
        }

        public static decimal? Median(List<Period> history)
        {
            if (history.Count == 0) return null;
            var vals = history.Select(x => x.Full.Value).OrderBy(x => x).ToList();
            return (vals[vals.Count/2] + vals[(vals.Count-1)/2])/2;
        }
    }
}
