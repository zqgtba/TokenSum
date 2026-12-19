using System;
using System.IO;
using System.Linq;
using TokenSum;
using System.Windows;
using System.Windows.Controls;

class Check
{
    static void Assert(bool ok, string msg) { if(!ok) throw new Exception(msg); }
    static Tokens Count(long i, long c, long w, long o)
    {
        return new Tokens { input_tokens=i, cached_input_tokens=c, cache_write_input_tokens=w, output_tokens=o, total_tokens=i+o };
    }
    static string Event(DateTimeOffset t, int amount, int percent, long reset)
    {
        return "{\"timestamp\":\""+t.ToString("o")+"\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\","+
            "\"info\":{\"total_token_usage\":{\"input_tokens\":"+amount+",\"total_tokens\":"+amount+"},"+
            "\"last_token_usage\":{\"input_tokens\":100,\"total_tokens\":100}},"+
            "\"rate_limits\":{\"limit_id\":\"codex\",\"plan_type\":\"team\",\"primary\":{\"window_minutes\":300,"+
            "\"resets_at\":"+reset+",\"used_percent\":"+percent+"}}}}\n";
    }
    static void Test()
    {
        var a = Rate.Lookup("gpt-6.3-astra");
        Assert(a.Cost(Count(272000,200000,1000,1000)) == .698m, "short incl write");
        Assert(a.Cost(Count(272001,200000,1000,1000)) == 1.376016m, "long");
        Assert(Rate.Lookup("gpt-6.1-sol").Cost(Count(200000,100000,0,1000)) == .22m, "sol");
        Assert(Rate.Lookup("codex-auto-review") == null && Rate.Lookup("gpt-6.3-astra-new") == null, "unknown");
        Assert(Rate.Lookup("gpt-6.3-astra-2026-12-12")==a, "snapshot");
        var t = DateTimeOffset.Now;
        long reset = t.ToUnixTimeSeconds()+1000;
        var dir = Path.Combine(Path.GetTempPath(),"TS2-"+Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir,"sessions","a.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        try
        {
            var scanner = new Scanner();
            string ctx = "{\"type\":\"turn_context\",\"payload\":{\"turn_id\":\"t\",\"model\":\"gpt-6.2-sol\",\"effort\":\"high\"}}\n";
            string meter = "{\"type\":\"token_usage_record\",\"timestamp\":\""+t.ToString("o")+"\",\"payload\":{\"turn_id\":\"t\",\"response_id\":\"r1\",\"usage\":{\"input_tokens\":100,\"total_tokens\":100}}}\n";
            File.WriteAllText(path,ctx+meter);
            Assert(scanner.Scan(dir,t).All.Count == 1,"pending");
            var ev = Event(t,2400,0,reset-3);
            File.AppendAllText(path,ev.Substring(0,50));
            Assert(scanner.Scan(dir,t).Current == null,"incomplete");
            File.AppendAllText(path,ev.Substring(50)+ev+meter.Replace("r1","r2").Replace("\"usage\"","\"model\":\"gpt-6.3-astra\",\"usage\"")+Event(t,2500,10,reset));
            var result = scanner.Scan(dir,t);
            Assert(result.Errors == 0 && result.All.Count == 2 && result.Current.Total.Sum.total_tokens==200, "no double count");
            Assert(result.All[0].FromContext && result.All[0].Effort=="high" && result.All[1].Model=="gpt-6.3-astra","model precedence");
            Assert(result.Current.Full==.01m && result.Current.Tokens100==2000, "window scaling");
            Assert(scanner.Scan(dir,t.AddHours(1)).Current==null, "expired");
            File.WriteAllText(path,ctx+Event(t,1100,30,reset)+Event(t,1200,40,reset)+Event(t,1300,50,reset));
            result = scanner.Scan(dir,t);
            Assert(result.Current.Full == .002m && result.Current.Start==30 && result.Compare(0).Single().Points==20,"legacy partial");
        }
        finally { Directory.Delete(dir,true); }
        var runs = Enumerable.Range(0,9).Select(i=>new Sample(t.AddMinutes(i-9),Count(1000,0,0,0),
            i<4?"gpt-6.3-astra":"gpt-6.2-sol",new Record.Payload{effort="high"},null)
            {Reset=t.AddHours(1),Plan=i==8?"PLUS":"TEAM",Percent=i<4?2*i:20+2*i}).ToList();
        var report = new Report(runs,t);
        Assert(report.Compare(0).Sum(x=>x.Points)==12 && report.Compare(1).Count()==3,"isolate model and plan");
        Assert(report.Compare(0).Single(x=>x.Plan=="PLUS").Full==null,"small sample");
        Console.WriteLine("Synthetic checks passed");
    }
    static void DashboardTest(Report live)
    {
        var ui = new Dashboard();
        var body = (FrameworkElement)ui.View.Content;
        var mode = (ComboBox)ui.View.FindName("Group");
        var rows = (StackPanel)ui.View.FindName("Rows");
        ui.Display(live,live.Now);
        ((RadioButton)ui.View.FindName("All")).IsChecked=true;
        foreach(string key in new[]{"UsageTab","CompareTab","HistoryTab","PriceTab"})
        {
            ((RadioButton)ui.View.FindName(key)).IsChecked=true;
            for(int i=0;i<3;i++)
            {
                mode.SelectedIndex=i;
                body.Measure(new Size(1000,730));
                body.Arrange(new Rect(0,0,1000,730));
                body.UpdateLayout();
                Assert(rows.Children.Count>0,key);
                foreach(var grid in rows.Children.OfType<Grid>())
                    foreach(TextBlock cell in grid.Children)
                    {
                        var text=new TextBlock {Text=cell.Text,FontFamily=cell.FontFamily,FontSize=cell.FontSize,FontWeight=cell.FontWeight};
                        text.Measure(new Size(1000,40));
                        if(text.DesiredSize.Width>cell.ActualWidth+3) Console.WriteLine("Narrow {0}: {1} {2}/{3}",key,cell.Text,text.DesiredSize.Width,cell.ActualWidth);
                    }
            }
        }
        ui.Display(new Report(new Sample[0],live.Now),live.Now);
        Assert(((TextBlock)ui.View.FindName("Full")).Text=="—","empty quota");
        Console.WriteLine("UI checks passed");
    }

    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            Test();
            var sw=System.Diagnostics.Stopwatch.StartNew();
            var s=new Scanner();
            var r=s.Scan(args[0], DateTimeOffset.Now);
            var total = new Summary(r.All);
            Console.WriteLine("Scan {0} ms errors {1} total {2} requests {3} long {4} inferred {5} dollars {6} coverage {7:F2}%",
                sw.ElapsedMilliseconds,r.Errors,total.Sum.total_tokens,total.Requests,total.LongRequests,total.Inferred,total.Cost,total.Coverage);
            foreach(var g in r.All.GroupBy(x=>x.Model))
                Console.WriteLine("{0} {1} {2} {3}",g.Key,g.Count(),g.Sum(x=>x.Count.total_tokens),g.Sum(x=>x.Cost));
            foreach(var g in r.Periods.Take(4))
                Console.WriteLine("{0} {1} {2}% {3} tokens USD {4} full USD {5:F2} {6:F2}%",g.Latest.Time.LocalDateTime,g.Latest.Plan,g.Points,
                    g.Total.Sum.total_tokens,g.Basis.Cost,g.Full,g.Basis.Coverage);
            foreach(var g in r.Compare(0).Where(x=>x.Points>0))
                Console.WriteLine("{0} {1} {2} runs {3}pt {4:N0} tok/pt USD {5:F2} full",g.Plan,g.Group,g.Runs,g.Points,g.PerPoint,g.Full);
            sw.Restart();s.Scan(args[0],DateTimeOffset.Now);Console.WriteLine("Refresh {0} ms",sw.ElapsedMilliseconds);
            DashboardTest(r);
            if (args.Length > 1) Preview.Save(args[1]);
        }
        catch (Exception e) {Console.Error.WriteLine(e.GetBaseException().Message);Environment.ExitCode=1;}
    }
}
