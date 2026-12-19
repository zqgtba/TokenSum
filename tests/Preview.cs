using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TokenSum;

// Render the application's own WPF view off-screen. No session files are used.
static class Preview
{
    public static void Save(string path)
    {
        var now = new DateTimeOffset(new DateTime(2026, 12, 18, 14, 30, 0, DateTimeKind.Local));
        var samples = new List<Sample>();
        string[] models = { "gpt-6.2-sol", "gpt-6.3-astra", "gpt-6.2-sol", "gpt-6.1-terra" };
        string[] efforts = { "high", "medium", "medium", "high" };
        for (int day = 0; day < 5; day++)
        {
            for (int i = 0; i < 24; i++)
            {
                int group = i / 6;
                long input = 32000 + (i * 7319 + day * 2143) % 19000;
                long output = 1300 + (i * 179) % 1800;
                var usage = new Tokens {
                    input_tokens = input, cached_input_tokens = input * (6 + i % 3) / 10,
                    cache_write_input_tokens = 1000, output_tokens = output,
                    reasoning_output_tokens = output / 2, total_tokens = input + output
                };
                var time = now.AddDays(-day);
                samples.Add(new Sample(time.AddMinutes((i - 23) * 5), usage, models[group],
                    new Record.Payload { effort = efforts[group] }, null) {
                    Plan = "PLUS", Percent = i * 2, Reset = time.AddHours(3)
                });
            }
        }

        var ui = new Dashboard();
        ui.Display(new Report(samples, now), now);
        var body = (FrameworkElement)ui.View.Content;
        var size = new Size(ui.View.Width, 746);
        body.Measure(size);
        body.Arrange(new Rect(size));
        body.UpdateLayout();
        var image = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var drawing = background.RenderOpen())
            drawing.DrawRectangle(ui.View.Background, null, new Rect(size));
        image.Render(background);
        image.Render(body);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var file = File.Create(path)) encoder.Save(file);
    }
}
