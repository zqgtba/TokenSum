using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace TokenSum
{
    internal class Dashboard
    {
        internal readonly Window View;
        private readonly Scanner scanner = new Scanner();
        private readonly string root;
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        private Report report;
        private bool busy;
        private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(86,112,132));
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(19,108,105));
        private static readonly Brush Warning = new SolidColorBrush(Color.FromRgb(255,193,107));

        [STAThread]
        public static void Main()
        {
            var app = new Application();
            try { app.Run(new Dashboard().View); }
            catch (Exception e) { MessageBox.Show(e.GetBaseException().Message, "TokenSum", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        internal Dashboard()
        {
            root = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (String.IsNullOrWhiteSpace(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                View = (Window)XamlReader.Load(stream);
            View.Height = Math.Min(View.Height, SystemParameters.WorkArea.Height);
            Find<TextBlock>("Note").ToolTip = root;
            Find<Button>("Refresh").Click += delegate { Refresh(); };
            foreach (var name in new[] {"Current", "Today", "Week", "All", "UsageTab", "CompareTab", "HistoryTab", "PriceTab"})
                Find<RadioButton>(name).Checked += delegate { Table(true); };
            Find<ComboBox>("Group").SelectionChanged += delegate { Table(true); };
            View.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.F5) Refresh(); };
            timer.Tick += delegate { Refresh(); };
            View.Loaded += delegate { Refresh(); timer.Start(); };
            View.Closed += delegate { timer.Stop(); };
        }

        private T Find<T>(string name) where T : FrameworkElement { return (T)View.FindName(name); }
        private void Set(string key, string value) { Find<TextBlock>(key).Text = value; }
        private static string N(decimal? value)
        {
            return value.HasValue ? value.Value.ToString("N0", CultureInfo.InvariantCulture) : "—";
        }
        private static string P(decimal value) { return value.ToString("0.##", CultureInfo.InvariantCulture) + "%"; }
        private static void Weights(Grid grid, params double[] weights)
        {
            for (int i = 0; i < weights.Length; i++)
                grid.ColumnDefinitions[i].Width = new GridLength(Math.Max(0, weights[i]), GridUnitType.Star);
        }

        private async void Refresh()
        {
            if (busy) return;
            busy = true;
            Find<Button>("Refresh").IsEnabled = false;
            try
            {
                Report result = await Task.Run(() => scanner.Scan(root, DateTimeOffset.Now));
                Display(result, DateTimeOffset.Now);
            }
            catch (Exception e)
            {
                Set("Status", "读取失败 · 15 秒后重试");
                Set("Note", e.GetBaseException().Message);
            }
            finally
            {
                Find<Button>("Refresh").IsEnabled = true;
                busy = false;
            }
        }



        private static string USD(decimal? x)
        {
            if (!x.HasValue) return "—";
            return "$" + x.Value.ToString(x > 0 && x < .01m ? "N4" : "N2",CultureInfo.InvariantCulture);
        }
        private static string Price(decimal x)
        {
            return "$" + x.ToString("0.00#",CultureInfo.InvariantCulture);
        }
        private static string Cover(Summary g)
        {
            if (g.Sum.total_tokens==0) return "—";
            return P(Math.Floor(g.Coverage*10)/10);
        }
        private static string MoneyFor(Summary g)
        {
            return USD(g.Cost) + (g.Cost.HasValue && g.Coverage<100 ? "*" : "");
        }
        internal void Display(Report value, DateTimeOffset now)
        {
            report = value;
            var g = report.Current;
            var last = report.Periods.FirstOrDefault();
            Set("Status", "每 15 秒刷新   ·   " + now.LocalDateTime.ToString("HH:mm:ss"));
            decimal used = g == null ? 0 : g.Latest.Percent;
            Weights(Find<Grid>("Meter"), (double)used, (double)(100-used));
            Find<Border>("Fill").Background = used>=85 ? Warning : Brushes.Turquoise;
            Set("Quota","5 小时额度已用" + (g==null?"":"   ·   "+g.Latest.Plan));
            Set("Used",g==null?"—":P(used));
            Set("Reset",g==null ? (last==null?"暂无额度记录":"上个窗口已结束") :
                g.Latest.Reset.LocalDateTime.ToString("HH:mm:ss")+" 重置    ·    剩余 "+P(100-used));
            decimal? full = g==null?null:g.Full, tokens = g==null?null:g.Tokens100;
            Set("Full",USD(full));
            Set("Money","已用  "+(g==null?"—":MoneyFor(g.Total))+"     剩余  "+USD(full*(100-used)/100));
            Set("Per","每 1%  "+USD(full/100));
            Set("Tokens",N(tokens));
            Set("Remaining","预计剩余  "+N(tokens*(100-used)/100));
            Set("Each","每 1%  "+N(tokens/100));
            string formula = "等待新窗口的额度记录。可切换到「全部」或「历史窗口」查看过往用量。";
            if (g!=null)
            {
                formula = (g.Start>0 ? "自已用 "+P(g.Start)+" 起，新增 " : "本窗口 ")+ N(g.Basis.Sum.total_tokens) +
                    " tokens   ·   计价覆盖 "+Cover(g.Basis)+"   ·   "+
                    (full.HasValue ? USD(g.Basis.Cost)+" ÷ "+P(g.Points)+" ≈ "+USD(full) :
                    (g.Points<=0 ? "等待额度百分比上升" : "暂无可计价请求"));
                if (g.Points>0 && g.Points<5) formula+="   ·   样本较少";
                if (g.Basis.Coverage<100) formula+="   ·   未定价部分未计入美元";
            }
            Set("Formula",formula);
            Set("AsOf",last==null?"":"最新额度记录  "+last.Latest.Time.LocalDateTime.ToString("MM/dd HH:mm:ss"));
            var past = last==null || last.Latest.Plan=="未知" ? new List<Period>() : report.History(last.Latest.Plan);
            Set("Reference",past.Count==0 ? "暂无符合条件的同套餐历史窗口" :
                last.Latest.Plan+"   ·   近 "+past.Count+" 个有效窗口的满额中位数   "+USD(Report.Median(past))+
                "      范围   "+USD(past.Min(p=>p.Full))+" – "+USD(past.Max(p=>p.Full)));
            Set("Note",report.Errors>0 ? "读取日志时遇到 "+report.Errors+" 处异常，结果可能不完整。" :
                report.All.Count==0 ? "未找到 Codex 用量日志。读取目录  "+root :
                "仅统计本机。美元按 OpenAI Standard 单价折算，* 表示只计已定价部分。模型组合、缓存比例及其他设备用量会影响估值。");
            Table(false);
        }

        private bool On(string name) { return Find<RadioButton>(name).IsChecked==true; }
        private readonly Brush faint = new SolidColorBrush(Color.FromRgb(247,250,252));
        private readonly Brush tint = new SolidColorBrush(Color.FromRgb(229,245,240));
        private double[] widths;
        private int left;
        private StackPanel rows;
        private void Header(int alignLeft,double[] weights,params string[] labels)
        {
            widths=weights;
            left=alignLeft;
            var grid=Find<Grid>("Head");
            grid.Children.Clear();
            grid.ColumnDefinitions.Clear();
            Cells(grid,true,false,labels);
        }
        private void Cells(Grid grid,bool header,bool highlight,string[] labels)
        {
            foreach(double w in widths) grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w,GridUnitType.Star)});
            for(int i=0;i<labels.Length;i++)
            {
                bool important = !header && (i==0 || i==labels.Length-1);
                var text = new TextBlock {Text=labels[i], FontSize=header?12:13,
                    Margin=new Thickness(7,0,7,0), TextAlignment=i<left?TextAlignment.Left:TextAlignment.Right,
                    TextTrimming=TextTrimming.CharacterEllipsis, VerticalAlignment=VerticalAlignment.Center,
                    Foreground=header ? Muted : (highlight || i==labels.Length-1 ? Accent : View.Foreground),
                    FontWeight=important?FontWeights.SemiBold:FontWeights.Normal};
                Grid.SetColumn(text,i);
                grid.Children.Add(text);
            }
        }
        private void Row(string tip,bool highlight,params string[] labels)
        {
            var grid=new Grid{ Height=35,ToolTip=tip,Background=highlight?tint:
                (rows.Children.Count%2==0?Brushes.White:faint)};
            Cells(grid,false,highlight,labels);
            rows.Children.Add(grid);
        }
        private void Table(bool reset)
        {
            if(report==null) return;
            rows=Find<StackPanel>("Rows");
            var scroll=Find<ScrollViewer>("List");
            double offset=reset?0:scroll.VerticalOffset;
            rows.Children.Clear();
            bool usage=On("UsageTab"), compare=On("CompareTab");
            Find<Border>("Breakdown").Visibility=Visibility.Collapsed;
            Find<StackPanel>("Ranges").Visibility=usage?Visibility.Visible:Visibility.Collapsed;
            Find<StackPanel>("Grouping").Visibility=usage || compare ? Visibility.Visible:Visibility.Collapsed;
            int mode=Find<ComboBox>("Group").SelectedIndex;
            string key=mode==1?"模型":mode==2?"推理强度":"模型  /  推理强度";
            if(usage) Usage(mode,key);
            else if(compare) Compare(mode,key);
            else if(On("PriceTab")) Prices();
            else History();
            if(rows.Children.Count==0) rows.Children.Add(new TextBlock{ Text="暂无符合条件的用量记录",
                Foreground=Muted, Margin=new Thickness(8,18,0,0) });
            var label=Find<TextBlock>("SummaryLine");
            label.ToolTip=label.Text;
            scroll.UpdateLayout();
            bool bar=scroll.ComputedVerticalScrollBarVisibility==Visibility.Visible;
            Find<Grid>("Head").Margin=new Thickness(0,0,bar?SystemParameters.VerticalScrollBarWidth:0,0);
            scroll.ScrollToVerticalOffset(offset);
        }

        private void Usage(int mode,string key)
        {
            var data=report.Range(On("Today")?1:On("Week")?2:On("All")?3:0).ToList();
            var sum=new Summary(data);
            var groups=data.GroupBy(x=>x.Key(mode)).Select(x=>new { Key=x.Key, Total=new Summary(x) })
                .OrderByDescending(x=>x.Total.Sum.total_tokens);
            Set("SummaryLine",N(sum.Sum.total_tokens)+" tokens    ·    "+N(sum.Requests)+" 次请求    ·    API "+MoneyFor(sum)+"    ·    覆盖 "+Cover(sum));
            Header(1,new double[]{24,7,13,13,10,10,13,10},key,"次数","非缓存输入","缓存读取","输出","其中推理","总 tokens","API 等值");
            foreach(var item in groups)
            {
                var g=item.Total;
                var t=g.Sum;
                string tip=item.Key+"\n普通输入 "+N(t.input_tokens-t.cached_input_tokens-t.cache_write_input_tokens)+
                    "   缓存写入 "+N(t.cache_write_input_tokens)+"   缓存读取 "+N(t.cached_input_tokens)+
                    "\n长请求 "+N(g.LongRequests)+" 次   依据同轮上下文补全模型 "+N(g.Inferred)+" 次"+
                    "\n计价覆盖 "+Cover(g)+"   未计价 "+N(t.total_tokens-g.Priced)+" tokens";
                Row(tip,false,item.Key,N(g.Requests),N(t.input_tokens-t.cached_input_tokens),N(t.cached_input_tokens),
                    N(t.output_tokens),N(t.reasoning_output_tokens),N(t.total_tokens),MoneyFor(g));
            }
            if (sum.Requests > 0)
                Row("长请求 "+N(sum.LongRequests)+" 次   ·   写入 "+N(sum.Sum.cache_write_input_tokens)+" tokens",
                    true,"合计",N(sum.Requests),N(sum.Sum.input_tokens-sum.Sum.cached_input_tokens),N(sum.Sum.cached_input_tokens),
                    N(sum.Sum.output_tokens),N(sum.Sum.reasoning_output_tokens),N(sum.Sum.total_tokens),MoneyFor(sum));
            if(sum.Cost.HasValue)
            {
                Find<Border>("Breakdown").Visibility=Visibility.Visible;
                Set("Charge","API 等值构成      非缓存输入  "+USD(sum.Dollars-sum.ReadCost-sum.OutputCost)+
                    "     +     缓存读取  "+USD(sum.ReadCost)+"     +     输出  "+USD(sum.OutputCost)+
                    "      ≈      "+MoneyFor(sum));
            }
            Set("Detail","非缓存输入含写入，输出含推理。未计价 "+N(sum.Sum.total_tokens-sum.Priced)+
                " tokens。"+(sum.Inferred>0 ? N(sum.Inferred)+" 次请求从同轮上下文补全模型。":"")+"悬停查看明细。");
        }

        private void Compare(int mode,string key)
        {
            Set("SummaryLine","全部历史   ·   按套餐分开估算   ·   仅使用连续同组的请求");
            Header(2,new double[]{10,26,8,13,14,15,14},"套餐",key,"段数","累计百分点","每 1% tokens","满额 tokens","满额 API");
            foreach(var g in report.Compare(mode))
                Row(g.Runs==0?"样本不足":N(g.Basis.Requests)+" 次请求   ·   "+N(g.Basis.Sum.total_tokens)+
                    " tokens   ·   "+MoneyFor(g.Basis)+"   ·   覆盖 "+Cover(g.Basis),false,g.Plan,g.Group,
                    N(g.Runs),g.Runs>0?g.Points.ToString("0.##"):"—",N(g.PerPoint),N(g.PerPoint*100),
                    USD(g.Full)+(g.Full.HasValue && g.Basis.Coverage<100?"*":""));
            Set("Detail","每段至少 3 次请求且额度增加 ≥ 5 个百分点。按累计用量 ÷ 累计百分点折算，样本不足显示 —。并发与额度更新延迟会影响结果。"+
                (mode==2?" 同一强度可包含多个模型。":""));
        }
        private void History()
        {
            Set("SummaryLine",report.Periods.Count+" 个窗口    ·    按最后记录时间排序    ·    悬停查看模型组成与计价覆盖");
            Header(2,new double[]{20,10,11,12,15,10,12,10},"重置时间","套餐","已用","观测增量","本机 tokens","已用 API","满额 tokens","满额 API");
            foreach(var g in report.Periods)
            {
                var models=g.Data.Where(s=>s.Count.total_tokens>0).GroupBy(s=>s.Key(0)).Select(x=>x.Key+"   "+N(x.Sum(i=>i.Count.total_tokens)));
                string tip=String.Join("\n",models)+"\n计价覆盖 "+Cover(g.Basis)+"   从 "+P(g.Start)+" 起计算"+
                    (g.Points<5?"   样本较少":"");
                Row(tip,g==report.Current,g.Latest.Reset.LocalDateTime.ToString("yy/MM/dd  HH:mm")+(g==report.Current?"  当前":""),
                    g.Latest.Plan,P(g.Latest.Percent),P(g.Points),N(g.Total.Sum.total_tokens),MoneyFor(g.Total),N(g.Tokens100),
                    USD(g.Full)+(g.Full.HasValue && g.Basis.Coverage<100?"*":""));
            }
            Set("Detail","首条记录已用超过 1% 时，满额估算只采用之后的增量。历史中位数选取同套餐最近 10 个已到期、观测 ≥ 20 个百分点且计价覆盖 ≥ 90% 的窗口。");
        }
        private void Prices()
        {
            Set("SummaryLine","OpenAI Standard    ·    美元 / 百万 tokens    ·    2026-12-19 核对    ·    每格为 短 / 长 上下文");
            Header(1,new double[]{24,19,19,19,19},"模型","普通输入","缓存读取","写入（30 分钟）","输出（含推理）");
            foreach(var x in Rate.List)
                Row("https://developers.openai.com/api/docs/pricing",false,x.Model,Price(x.Input)+" / "+Price(x.Input*2),
                    Price(x.Read)+" / "+Price(x.Read*2),Price(x.Write)+" / "+Price(x.Write*2),Price(x.Output)+" / "+Price(x.Output*1.5m));
            foreach(var model in report.All.Select(x=>x.Model).Distinct().Where(m=>Rate.Lookup(m)==null))
                Row("没有匹配的公开单价，未计入金额。",false,model,"—","—","—","未计价");
            Set("Detail","单次输入含缓存超过 272,000 tokens 时整次按长价计算。推理强度不另乘系数。只折算模型 token，未计工具费及加速等附加费。价格为离线快照，来源见 README。");
        }
    }
}
