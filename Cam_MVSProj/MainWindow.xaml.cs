using MvCameraControl;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Size = System.Drawing.Size;

namespace Cam_MVSProj
{
    public partial class MainWindow : Window
    {
        public class AdvancedColorDetector
        {
            public class ColorInfo
            {
                public string Name { get; set; }
                public double Confidence { get; set; } 
                public (int R, int G, int B) RGB { get; set; }
                public bool IsDetected { get; set; }
            }

            private readonly Dictionary<string, (double minHue, double maxHue, double minSaturation, double minValue)> colorRanges =
                new Dictionary<string, (double, double, double, double)>
            {
                {"Красный", (0, 15, 0.4, 0.2)},
                {"Красный2", (345, 360, 0.4, 0.2)},
                {"Жёлтый", (15, 45, 0.4, 0.2)},
                {"Желтый", (45, 75, 0.4, 0.2)},
                {"Зеленый", (75, 165, 0.4, 0.2)},
                {"Голубой", (165, 195, 0.4, 0.2)},
                {"Синий", (195, 270, 0.4, 0.2)},
                {"Фиолетовый", (270, 285, 0.4, 0.2)},
                {"Розовый", (285, 345, 0.4, 0.2)}
            };

            private readonly Dictionary<string, Func<int, int, int, bool>> specialColors =
                new Dictionary<string, Func<int, int, int, bool>>
            {
                {"Черный", (r, g, b) => (r + g + b) / 3 < 30 && Math.Abs(r - g) < 20 && Math.Abs(r - b) < 20},
                {"Темно-серый", (r, g, b) =>
                    {
                        double avg = (r + g + b) / 3;
                        return avg >= 30 && avg < 100 && Math.Abs(r - g) < 30 && Math.Abs(r - b) < 30;
                    }
                },
                {"Серый", (r, g, b) =>
                    {
                        double avg = (r + g + b) / 3;
                        return avg >= 100 && avg < 200 && Math.Abs(r - g) < 40 && Math.Abs(r - b) < 40;
                    }
                },
                {"Светло-серый", (r, g, b) =>
                    {
                        double avg = (r + g + b) / 3;
                        return avg >= 200 && avg < 230 && Math.Abs(r - g) < 40 && Math.Abs(r - b) < 40;
                    }
                },
                {"Белый", (r, g, b) => r > 230 && g > 230 && b > 230},
                {"Коричневый", (r, g, b) =>
                    {
                       return r > 100 && g > 80 && g < r && b < 70 && (r + g + b) / 3 < 150;
                    }
                }
            };
            private (double Hue, double Saturation, double Value) RGBtoHSV(int r, int g, int b)
            {
                double red = r / 255.0;
                double green = g / 255.0;
                double blue = b / 255.0;

                double max = Math.Max(Math.Max(red, green), blue);
                double min = Math.Min(Math.Min(red, green), blue);
                double delta = max - min;

                double hue = 0;
                double saturation = (max == 0) ? 0 : delta / max;
                double value = max;

                if (delta != 0)
                {
                    if (max == red)
                        hue = 60 * (((green - blue) / delta) % 6);
                    else if (max == green)
                        hue = 60 * (((blue - red) / delta) + 2);
                    else if (max == blue)
                        hue = 60 * (((red - green) / delta) + 4);
                }

                if (hue < 0) hue += 360;

                return (hue, saturation, value);
            }
            private double RGBtoHue(int r, int g, int b)
            {
                double red = r / 255.0;
                double green = g / 255.0;
                double blue = b / 255.0;

                double max = Math.Max(Math.Max(red, green), blue);
                double min = Math.Min(Math.Min(red, green), blue);
                double delta = max - min;

                if (delta == 0) return 0;

                double hue = 0;
                if (max == red)
                    hue = 60 * (((green - blue) / delta) % 6);
                else if (max == green)
                    hue = 60 * (((blue - red) / delta) + 2);
                else if (max == blue)
                    hue = 60 * (((red - green) / delta) + 4);

                if (hue < 0) hue += 360;
                return hue;
            }
            public ColorInfo DetectColor(int r, int g, int b)
            {

                foreach (var color in specialColors)
                {
                    if (color.Value(r, g, b))
                    {
                        return new ColorInfo
                        {
                            Name = color.Key,
                            Confidence = CalculateConfidence(r, g, b, color.Key),
                            RGB = (r, g, b),
                            IsDetected = true
                        };
                    }
                }

                var hsv = RGBtoHSV(r, g, b);
                double hue = hsv.Hue;
                double saturation = hsv.Saturation;
                double value = hsv.Value;

                if (saturation < 0.1)
                {
                    double brightness = (r + g + b) / 3;
                    if (brightness < 30) return new ColorInfo { Name = "Черный", Confidence = 90, RGB = (r, g, b), IsDetected = true };
                    if (brightness < 100) return new ColorInfo { Name = "Темно-серый", Confidence = 85, RGB = (r, g, b), IsDetected = true };
                    if (brightness < 200) return new ColorInfo { Name = "Серый", Confidence = 80, RGB = (r, g, b), IsDetected = true };
                    return new ColorInfo { Name = "Светло-серый", Confidence = 75, RGB = (r, g, b), IsDetected = true };
                }

                string detectedColor = "Неизвестный";
                double bestConfidence = 0;

                if ((hue >= 0 && hue <= 15) || (hue >= 345 && hue <= 360))
                {
                    if (saturation > 0.4 && value > 0.2)
                    {
                        double confidence = CalculateColorConfidence(hue, saturation, value, "Красный");
                        if (confidence > bestConfidence)
                        {
                            bestConfidence = confidence;
                            detectedColor = "Красный";
                        }
                    }
                }

                foreach (var range in colorRanges)
                {
                    if (range.Key == "Красный" || range.Key == "Красный2") continue;

                    if (hue >= range.Value.minHue && hue <= range.Value.maxHue)
                    {
                        if (saturation > range.Value.minSaturation && value > range.Value.minValue)
                        {
                            double confidence = CalculateColorConfidence(hue, saturation, value, range.Key);
                            if (confidence > bestConfidence)
                            {
                                bestConfidence = confidence;
                                detectedColor = range.Key;
                            }
                        }
                    }
                }

                if (bestConfidence < 50)
                {
                    detectedColor = DetectColorByRGB(r, g, b);
                    bestConfidence = 70;
                }

                return new ColorInfo
                {
                    Name = detectedColor,
                    Confidence = bestConfidence,
                    RGB = (r, g, b),
                    IsDetected = bestConfidence > 50
                };
            }
            private string DetectColorByRGB(int r, int g, int b)
            {
                int max = Math.Max(Math.Max(r, g), b);
                int min = Math.Min(Math.Min(r, g), b);
                int range = max - min;

                if (range < 30)
                {
                    if (max < 50) return "Черный";
                    if (max > 230) return "Белый";
                    return "Серый";
                }

                if (r > 180 && g > 180 && b < 120)
                {
                    if (r > g * 1.3) return "Желтый";
                    return "Желтый";
                }

                if (g > r && g > b)
                {
                    if (r > 150 && b < 100) return "Желто-зеленый";
                    if (r < 100 && b < 100) return "Зеленый";
                    return "Зеленоватый";
                }

                if (b > r && b > g)
                {
                    if (r > 150 && g < 100) return "Фиолетовый";
                    if (r > 100 && g > 100) return "Сиреневый";
                    return "Синий";
                }

                if (r > g && r > b)
                {
                    if (g > 150 && b < 100) return "Желтый";
                    if (g > 100 && b > 100) return "Розовый";
                    return "Красный";
                }

                return "Смешанный цвет";
            }
            private double CalculateColorConfidence(double hue, double saturation, double value, string colorName)
            {
                double confidence = 70;
                confidence += saturation * 20;

                if (value > 0.3 && value < 0.9)
                    confidence += 10;

                return Math.Min(confidence, 100);
            }
            private double CalculateConfidence(int r, int g, int b, string colorName)
            {
                int max = Math.Max(Math.Max(r, g), b);
                int min = Math.Min(Math.Min(r, g), b);
                int range = max - min;

                double confidence = 80;

                if (colorName.Contains("черный") || colorName.Contains("серый") || colorName.Contains("белый"))
                {
                    confidence += (30 - range) * 0.5;
                }
                else
                {
                    confidence += Math.Min(range * 0.3, 20);
                }

                return Math.Min(Math.Max(confidence, 0), 100);
            }
            public ColorInfo GetDominantColor(System.Drawing.Bitmap bmp, int sampleStep = 10)
            {
                try
                {
                    Dictionary<string, int> colorVotes = new Dictionary<string, int>();
                    long totalR = 0, totalG = 0, totalB = 0;
                    int sampleCount = 0;

                    for (int y = 0; y < bmp.Height; y += sampleStep)
                    {
                        for (int x = 0; x < bmp.Width; x += sampleStep)
                        {
                            var pixelColor = bmp.GetPixel(x, y);
                            var colorInfo = DetectColor(pixelColor.R, pixelColor.G, pixelColor.B);

                            if (colorInfo.IsDetected)
                            {
                                string colorName = colorInfo.Name;
                                if (!colorVotes.ContainsKey(colorName))
                                    colorVotes[colorName] = 0;
                                colorVotes[colorName]++;

                                totalR += pixelColor.R;
                                totalG += pixelColor.G;
                                totalB += pixelColor.B;
                                sampleCount++;
                            }
                        }
                    }

                    if (sampleCount == 0)
                        return new ColorInfo { Name = "Нет данных", Confidence = 0, RGB = (0, 0, 0), IsDetected = false };

                    string dominantColor = "Неизвестный";
                    int maxVotes = 0;
                    foreach (var vote in colorVotes)
                    {
                        if (vote.Value > maxVotes)
                        {
                            maxVotes = vote.Value;
                            dominantColor = vote.Key;
                        }
                    }

                    int avgR = (int)(totalR / sampleCount);
                    int avgG = (int)(totalG / sampleCount);
                    int avgB = (int)(totalB / sampleCount);

                    var avgColorInfo = DetectColor(avgR, avgG, avgB);

                    if (avgColorInfo.Name != dominantColor && colorVotes.Count > 1)
                    {
                        int dominantVotes = colorVotes.ContainsKey(dominantColor) ? colorVotes[dominantColor] : 0;
                        int avgColorVotes = colorVotes.ContainsKey(avgColorInfo.Name) ? colorVotes[avgColorInfo.Name] : 0;

                        if (avgColorVotes > dominantVotes * 0.7)
                        {
                            dominantColor = avgColorInfo.Name;
                        }
                    }

                    double confidence = (double)maxVotes / sampleCount * 100;

                    return new ColorInfo
                    {
                        Name = dominantColor,
                        Confidence = Math.Min(confidence, 100),
                        RGB = (avgR, avgG, avgB),
                        IsDetected = confidence > 30
                    };
                }
                catch (Exception ex)
                {
                    return new ColorInfo
                    {
                        Name = $"Ошибка: {ex.Message}",
                        Confidence = 0,
                        RGB = (0, 0, 0),
                        IsDetected = false
                    };
                }
            }
        }


        private readonly DeviceTLayerType enumTLayerType = DeviceTLayerType.MvGigEDevice | DeviceTLayerType.MvUsbDevice;
        private List<IDeviceInfo> deviceInfoList = new List<IDeviceInfo>();
        private IDevice device = null;
        private bool isGrabbing = false;
        private Thread receiveThread = null;
        private DispatcherTimer fpsTimer;
        private int frameCounter = 0;
        private Dictionary<string, int> colorCounters = new Dictionary<string, int>();
        private DateTime lastColorDetection = DateTime.MinValue;
        private readonly TimeSpan colorDetectionCooldown = TimeSpan.FromSeconds(2);
        private AdvancedColorDetector colorDetector = new AdvancedColorDetector();

        public MainWindow()
        {
            InitializeComponent();
            InitializeFpsTimer();
            InitializeColorCounters();
            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
        }

        private void InitializeColorCounters()
        {

            colorCounters["Красный"] = 0;
            colorCounters["Зеленый"] = 0;
            colorCounters["Синий"] = 0;
            colorCounters["Желтый"] = 0;
            colorCounters[""] = 0;
            colorCounters["Фиолетовый"] = 0;
            colorCounters["Розовый"] = 0;
            colorCounters["Голубой"] = 0;
            colorCounters["Коричневый"] = 0;
            colorCounters["Всего"] = 0;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                SDKSystem.Initialize();
                RefreshDeviceList();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка инициализации: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            StopGrabbing();
            if (device != null)
            {
                device.Close();
                device = null;
            }
            SDKSystem.Finalize();
        }

        private void InitializeFpsTimer()
        {
            fpsTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            fpsTimer.Tick += (s, e) =>
            {
                txtFps.Text = $"FPS: {frameCounter}";
                frameCounter = 0;
            };
            fpsTimer.Start();
        }

        private void RefreshDeviceList()
        {
            cmbCameras.Items.Clear();
            int nRet = DeviceEnumerator.EnumDevices(enumTLayerType, out deviceInfoList);

            if (nRet != MvError.MV_OK || deviceInfoList.Count == 0)
            {
                txtStatus.Text = "Камеры не обнаружены";
                return;
            }

            foreach (var deviceInfo in deviceInfoList)
            {
                cmbCameras.Items.Add($"{deviceInfo.ModelName} (SN: {deviceInfo.SerialNumber})");
            }

            cmbCameras.SelectedIndex = 0;
            txtStatus.Text = $"Найдено {deviceInfoList.Count} камер";
        }

        private void btnConnect_Click(object sender, RoutedEventArgs e)
        {
            if (cmbCameras.SelectedIndex == -1)
            {
                MessageBox.Show("Выберите камеру из списка", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                if (device != null)
                {
                    device.Close();
                    device = null;
                }

                txtStatus.Text = $"Подключение к камере {deviceInfoList[cmbCameras.SelectedIndex].ModelName}...";
                device = DeviceFactory.CreateDevice(deviceInfoList[cmbCameras.SelectedIndex]);
                int result = device.Open();

                if (result != MvError.MV_OK)
                {
                    txtStatus.Text = $"Ошибка подключения: {result:X}";
                    return;
                }

                ConfigureCameraParameters();
                btnStart.IsEnabled = true;
                txtStatus.Text = $"Камера {deviceInfoList[cmbCameras.SelectedIndex].ModelName} подключена";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка подключения: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ConfigureCameraParameters()
        {
            try
            {
                SetParameter("AcquisitionMode", "Continuous");
                SetParameter("TriggerMode", "Off");
                SetParameter("ExposureTime", 10000.0f);
                SetParameter("Width", 1920);
                SetParameter("Height", 1080);
                SetParameter("Gain", 10.0f);
                SetParameter("PixelFormat", "BayerRG8");
                SetParameter("AcquisitionFrameRate", 30.0f);    
                SetParameter("AcquisitionFrameRateEnable", true); 
                SetParameter("ExposureAuto", "Off");     
                SetParameter("GainAuto", "Off");     
                SetParameter("BalanceWhiteAuto", "Off"); 
                SetParameter("Brightness", 50.0f);               
                SetParameter("Gamma", 1.0f);                     
                SetParameter("BalanceRatioRed", 1.8f);           
                SetParameter("BalanceRatioGreen", 1.0f);      
                SetParameter("BalanceRatioBlue", 1.4f);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Ошибка настройки камеры: {ex}");
            }
        }

        private void btnApplySettings_Click(object sender, RoutedEventArgs e)
        {
            if (device == null || !isGrabbing)
            {
                MessageBox.Show("Сначала подключите камеру и запустите захват");
                return;
            }

            try
            {

                bool wasGrabbing = isGrabbing;
                if (wasGrabbing) StopGrabbing();

                ApplyCameraSettings();

                if (wasGrabbing) StartGrabbing();

                txtStatus.Text = "Настройки применены";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка применения настроек: {ex.Message}");
            }
        }
   
        private void ApplyCameraSettings()
        {
            var resolution = cmbResolution.SelectedItem as ComboBoxItem;
            string[] dimensions = resolution.Content.ToString().Split('x');
            int width = int.Parse(dimensions[0]);
            int height = int.Parse(dimensions[1]);

            float fps = float.Parse(txtFpsValue.Text);
            float exposure = float.Parse(txtExposure.Text);
            float gain = float.Parse(txtGain.Text);

            SetParameter("Width", width);
            SetParameter("Height", height);
            SetParameter("AcquisitionFrameRate", fps);
            SetParameter("ExposureTime", exposure);
            SetParameter("Gain", gain);
            

        }


        private void SetParameter(string parameterName, object value)
        {
            int result;
            if (value is string stringValue)
                result = device.Parameters.SetEnumValueByString(parameterName, stringValue);
            else if (value is float floatValue)
                result = device.Parameters.SetFloatValue(parameterName, floatValue);
            else if (value is int intValue)
                result = device.Parameters.SetIntValue(parameterName, intValue);
            else
                throw new ArgumentException($"Неизвестный тип значения для параметра {parameterName}");

            if (result != MvError.MV_OK)
                throw new Exception($"Не удалось установить параметр {parameterName}. Ошибка: {result:X}");
        }

        private void btnStart_Click(object sender, RoutedEventArgs e)
        {
            StartGrabbing();
            btnStart.IsEnabled = false;
            btnStop.IsEnabled = true;
            txtStatus.Text = "Захват изображения запущен";
        }

        private void btnStop_Click(object sender, RoutedEventArgs e)
        {
            StopGrabbing();
            btnStart.IsEnabled = true;
            btnStop.IsEnabled = false;
            txtStatus.Text = "Захват изображения остановлен";
            ConfigureCameraParameters();
        }

        private void StartGrabbing()
        {
            if (isGrabbing) return;

            isGrabbing = true;
            receiveThread = new Thread(ReceiveThreadProcess)
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal
            };
            receiveThread.Start();
        }

        private void StopGrabbing()
        {
            if (!isGrabbing) return;

            isGrabbing = false;
            device.StreamGrabber.StopGrabbing();

            if (receiveThread != null && receiveThread.IsAlive)
            {
                if (!receiveThread.Join(1000))
                    receiveThread.Interrupt();
            }
            receiveThread = null;
        }

        private void ReceiveThreadProcess()
        {
            try
            {
                int result = device.StreamGrabber.StartGrabbing();
                if (result != MvError.MV_OK)
                {
                    Dispatcher.Invoke(() => txtStatus.Text = $"Ошибка запуска захвата: {result:X}");
                    return;
                }

                while (isGrabbing)
                {
                    try
                    {
                        IFrameOut frameOut;
                        result = device.StreamGrabber.GetImageBuffer(1000, out frameOut);

                        if (result == MvError.MV_OK)
                        {
                            ProcessFrame(frameOut);
                            Interlocked.Increment(ref frameCounter);
                        }
                        else if (result != 3)
                        {
                            Debug.WriteLine($"Ошибка получения кадра: {result}");
                        }
                    }
                    catch (ThreadInterruptedException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Ошибка в потоке захвата: {ex.Message}");
                    }
                }
            }
            finally
            {
                device.StreamGrabber.StopGrabbing();
            }
        }

        private void CountColorDetection(string colorName)
        {
            bool canDetect = DateTime.Now - lastColorDetection > colorDetectionCooldown;

            if (canDetect)
            {
                lastColorDetection = DateTime.Now;
                
                if (colorName != "Черный" &&
                     colorName != "Серый" &&
                      colorName != "Темно-серый" &&
                       colorName != "Коричневый" &&
                        colorName != "Смешанный цвет" &&
                     colorName != "Белый" &&
                     colorName != "Нет данных" &&
                     !colorName.Contains("Неизвестно"))
                {
                    if (colorCounters.ContainsKey(colorName))
                    {
                        colorCounters[colorName]++;
                    }
                    else
                    {
                        colorCounters[colorName] = 1;
                    }
                    colorCounters["Всего"]++;
                }
                
            }
        }

        
        private void ProcessFrame(IFrameOut frameOut)
        {
            try
            {
                string tempFile = Path.GetTempFileName() + ".bmp";
                try
                {
                    var formatInfo = new ImageFormatInfo { FormatType = ImageFormatType.Bmp };
                    int result = device.ImageSaver.SaveImageToFile(tempFile, frameOut.Image, formatInfo, CFAMethod.Equilibrated);

                    if (result == MvError.MV_OK)
                    {
                        var bitmap = LoadBitmapFromFile(tempFile);
                        if (bitmap != null)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                imgCameraView.Source = bitmap;
                                if (chkAnalyze.IsChecked == true)
                                {
                                    var analysis = AnalyzeImage(bitmap);
                                    UpdateUI(analysis.barcode, analysis.brightness, analysis.dominantColor);
                                }
                            });
                        }
                    }
                }
                finally
                {
                    if (File.Exists(tempFile)) File.Delete(tempFile);
                    device.StreamGrabber.FreeImageBuffer(frameOut);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Ошибка обработки кадра: {ex}");
            }
        }

        private BitmapImage LoadBitmapFromFile(string filePath)
        {
            try
            {
                var bitmap = new BitmapImage();
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read))
                {
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                }
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Ошибка загрузки изображения: {ex}");
                return null;
            }
        }

        private (string barcode, string brightness, string dominantColor) AnalyzeImage(BitmapSource bitmapSource)
        {
            try
            {
                var bmp = new System.Drawing.Bitmap(
                    bitmapSource.PixelWidth,
                    bitmapSource.PixelHeight,
                    System.Drawing.Imaging.PixelFormat.Format32bppRgb);

                var rect = new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height);
                var bmpData = bmp.LockBits(
                    rect,
                    System.Drawing.Imaging.ImageLockMode.WriteOnly,
                    bmp.PixelFormat);

                try
                {
                    bitmapSource.CopyPixels(Int32Rect.Empty, bmpData.Scan0, bmpData.Height * bmpData.Stride, bmpData.Stride);
                }
                finally
                {
                    bmp.UnlockBits(bmpData);
                }

                var brightness = AnalyzeBrightness(bmp);
                var color = GetDominantColorImproved(bmp); 

                bmp.Dispose();

                return (null, brightness, color);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Ошибка анализа изображения: {ex}");
                return (null, "Ошибка яркости", "Ошибка цвета");
            }
        }

        private string AnalyzeBrightness(System.Drawing.Bitmap bmp)
        {
            try
            {
                long total = 0;
                int count = 0;

                for (int y = 0; y < bmp.Height; y += 10)
                {
                    for (int x = 0; x < bmp.Width; x += 10)
                    {
                        var color = bmp.GetPixel(x, y);
                        total += (color.R + color.G + color.B) / 3;
                        count++;
                    }
                }

                int avg = (int)(total / count);
                if (avg < 50) return "Очень темно";
                if (avg < 120) return "Темное изображение";
                if (avg < 200) return "Нормальная яркость";
                return "Очень ярко";
            }
            catch { return "Ошибка анализа яркости"; }
        }

        private string GetDominantColorImproved(System.Drawing.Bitmap bmp)
        {
            try
            {
                var colorInfo = colorDetector.GetDominantColor(bmp, 10);

                if (colorInfo.IsDetected)
                {
                    CountColorDetection(colorInfo.Name);
                    CountColorDetection("Всего");

                    return $"{colorInfo.Name} (уверенность: {colorInfo.Confidence:F0}%)";
                }

                return "Цвет не определен";
            }
            catch (Exception ex)
            {
                return $"Ошибка: {ex.Message}";
            }
        }

        private void UpdateUI(string barcodeText, string brightnessInfo, string colorInfo)
        {
            Dispatcher.Invoke(() =>
            {

                string statsText = $"Яркость: {brightnessInfo}\n";
                statsText += $"Текущий цвет: {colorInfo}\n\n";
                statsText += "Статистика пачек :\n";
                statsText += "                  \n";

                var colorsWithDetections = colorCounters
                    .Where(kvp => kvp.Key != "Всего" && kvp.Value > 0)
                    .OrderByDescending(kvp => kvp.Value);

                foreach (var kvp in colorsWithDetections)
                {
                    statsText += $"{kvp.Key}: {kvp.Value} пачек\n";
                }

                statsText += $"-------------------\n";
                statsText += $"Всего: {colorCounters["Всего"]} пачек";

                txtAnalysisResult.Text = statsText;

                if (colorInfo.Contains("Красный"))
                    txtAnalysisResult.Foreground = Brushes.Red;
                else if (colorInfo.Contains("Зеленый"))
                    txtAnalysisResult.Foreground = Brushes.Green;
                else if (colorInfo.Contains("Синий"))
                    txtAnalysisResult.Foreground = Brushes.Blue;
                else if (colorInfo.Contains("Желтый"))
                    txtAnalysisResult.Foreground = Brushes.Black;
                else
                    txtAnalysisResult.Foreground = Brushes.Black;

            });
        }
        private void btnResetCounters_Click(object sender, RoutedEventArgs e)
        {
            foreach (var key in colorCounters.Keys.ToList())
            {
                colorCounters[key] = 0;
            }

            UpdateUI(null, "", "");
            txtStatus.Text = "Счетчики сброшены";
        }
    }
}