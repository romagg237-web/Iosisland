using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Management;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace iOSIsland
{
    public class Form1 : Form
    {
        [DllImport("user32.dll")]
        internal static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [StructLayout(LayoutKind.Sequential)]
        internal struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct AccentPolicy { public int AccentState; public int AccentFlags; public int GradientColor; public int AnimationId; }

        private int currentWidth = 160, currentHeight = 36;
        private int targetWidth = 160, targetHeight = 36;
        private int targetX, targetY;

        private bool isExpanded = false;
        private Timer animationTimer, dataTimer;

        private string timeStr = "";
        private string weatherStr = "--°C";
        private string cpuTempStr = "--°C";
        private int batteryPercent = 100;

        private Font fontBold = new Font("Segoe UI", 10, FontStyle.Bold);
        private Font fontSmall = new Font("Segoe UI", 8, FontStyle.Regular);

        public Form1()
        {
            SetupForm();
            
            dataTimer = new Timer { Interval = 1000 };
            dataTimer.Tick += (s, e) => UpdateData();
            dataTimer.Start();

            animationTimer = new Timer { Interval = 16 };
            animationTimer.Tick += (s, e) => Animate();
            animationTimer.Start();

            Task.Run(() => FetchWeather());
        }

        private void SetupForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = Color.Black;
            this.DoubleBuffered = true;

            this.Size = new Size(currentWidth, currentHeight);
            this.Location = new Point((Screen.PrimaryScreen.Bounds.Width - currentWidth) / 2, 10);
            targetX = this.Location.X;
            targetY = this.Location.Y;

            this.Load += (s, e) => EnableBlur();
            this.MouseEnter += (s, e) => SetExpanded(true);
            this.MouseLeave += (s, e) => SetExpanded(false);
        }

        private void EnableBlur()
        {
            var accent = new AccentPolicy { AccentState = 4, AccentFlags = 2, GradientColor = 0x00000000 };
            var accentStructSize = Marshal.SizeOf(accent);
            var accentPtr = Marshal.AllocHGlobal(accentStructSize);
            Marshal.StructureToPtr(accent, accentPtr, false);

            var data = new WindowCompositionAttributeData { Attribute = 19, SizeOfData = accentStructSize, Data = accentPtr };
            SetWindowCompositionAttribute(this.Handle, ref data);
            Marshal.FreeHGlobal(accentPtr);
        }

        private void SetExpanded(bool expand)
        {
            if (isExpanded == expand) return;
            isExpanded = expand;

            if (expand) {
                targetWidth = 320;
                targetHeight = 100;
            } else {
                targetWidth = 160;
                targetHeight = 36;
            }
            targetX = (Screen.PrimaryScreen.Bounds.Width - targetWidth) / 2;
        }

        private void Animate()
        {
            int step = 5;
            if (Math.Abs(currentWidth - targetWidth) > 1) currentWidth += (targetWidth - currentWidth) / step;
            if (Math.Abs(currentHeight - targetHeight) > 1) currentHeight += (targetHeight - currentHeight) / step;
            if (Math.Abs(this.Location.X - targetX) > 1) this.Location = new Point(this.Location.X + (targetX - this.Location.X) / step, this.Location.Y);

            if (currentWidth != this.Width || currentHeight != this.Height) {
                this.Size = new Size(currentWidth, currentHeight);
                this.Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, Width, Height), Height / 2)) {
                g.FillPath(new SolidBrush(Color.FromArgb(15, 15, 15)), path);
                g.DrawPath(new Pen(Color.FromArgb(40, 255, 255, 255), 1f), path);
            }

            if (isExpanded)
            {
                g.DrawString(weatherStr, new Font("Segoe UI", 20, FontStyle.Bold), Brushes.White, new PointF(20, 20));
                g.DrawString("Хромтау", fontSmall, Brushes.LightGray, new PointF(20, 55));
                
                Color cpuColor = (cpuTempStr.Contains("--") || cpuTempStr.Contains("ERR")) ? Brushes.Gray : 
                                 (int.Parse(cpuTempStr.Replace("°C", "")) > 75 ? Brushes.Red : Brushes.LightGreen);
                g.DrawString(cpuTempStr, new Font("Segoe UI", 20, FontStyle.Bold), cpuColor, new PointF(140, 20));
                g.DrawString("CPU", fontSmall, Brushes.LightGray, new PointF(140, 55));
                
                g.DrawString(timeStr, fontBold, Brushes.White, new PointF(240, 20));
                g.DrawString($"🔋 {batteryPercent}%", fontSmall, Brushes.LightGreen, new PointF(240, 40));
            }
            else
            {
                g.DrawString(timeStr, fontBold, Brushes.White, new PointF(20, 10));
                g.DrawString($"🔋 {batteryPercent}%", fontSmall, Brushes.LightGreen, new PointF(110, 12));
            }
        }

        private GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = radius * 2;
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void UpdateData()
        {
            timeStr = DateTime.Now.ToString("HH:mm");
            PowerStatus p = SystemInformation.PowerStatus;
            batteryPercent = (int)(p.BatteryLifePercent * 100);
            
            Task.Run(() => GetCpuTemperature());
            this.Invalidate();
        }

        private void GetCpuTemperature()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        double tempKelvin = Convert.ToDouble(obj["CurrentTemperature"]) / 10.0;
                        double tempCelsius = tempKelvin - 273.15;
                        
                        this.Invoke((MethodInvoker)delegate {
                            cpuTempStr = $"{Math.Round(tempCelsius)}°C";
                        });
                        return;
                    }
                }
                cpuTempStr = "ERR";
            }
            catch { cpuTempStr = "ERR"; }
        }

        private async Task FetchWeather()
        {
            try
            {
                using (HttpClient client = new HttpClient())
                {
                    string url = "https://api.open-meteo.com/v1/forecast?latitude=50.25&longitude=58.43&current_weather=true";
                    string response = await client.GetStringAsync(url);
                    using (JsonDocument doc = JsonDocument.Parse(response))
                    {
                        var root = doc.RootElement.GetProperty("current_weather");
                        double temp = root.GetProperty("temperature").GetDouble();
                        
                        this.Invoke((MethodInvoker)delegate {
                            weatherStr = $"{temp}°C";
                            this.Invalidate();
                        });
                    }
                }
            }
            catch { weatherStr = "ERR"; }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form1());
        }
    }
}