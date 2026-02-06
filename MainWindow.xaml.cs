using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InputInterceptorNS;
using Microsoft.Win32;
using System.Windows.Interop;
using System.IO;
using System.Diagnostics;
using System.Windows.Media.Animation;

namespace zxmapper
{
    public partial class MainWindow : Window
    {
        // Anti-Recoil and Deadzone features removed

        private void NumberValidationTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            TextBox textBox = sender as TextBox;
            string text = textBox.Text;
            int caretIndex = textBox.CaretIndex;
            string proposedText = text.Insert(caretIndex, e.Text);

            try
            {
                // Get the minimum and maximum values based on the text box name
                double min = 0;
                double max = 0;
                
                switch (textBox.Name)
                {
                    case "sensXTextBox":
                    case "sensYTextBox":
                        min = 1;
                        max = 100;
                        break;
                    case "expFactorTextBox":
                        min = 1;
                        max = 300;
                        break;
                    case "scaleFactorTextBox":
                        min = 0.1;
                        max = 300;
                        break;
                }

                // Validate the input
                double value = double.Parse(proposedText);
                if (value < min || value > max)
                {
                    e.Handled = true;
                    MessageBox.Show($"Please enter a value between {min} and {max}", "Invalid Value", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch
            {
                e.Handled = true;
                MessageBox.Show("Please enter a valid number", "Invalid Input", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            TextBox textBox = sender as TextBox;
            try
            {
                double value = double.Parse(textBox.Text);
                switch (textBox.Name)
                {
                    case "sensXTextBox":
                        if (mapper != null)
                            mapper.SetXSensitivity((int)value);
                        break;
                    case "sensYTextBox":
                        if (mapper != null)
                            mapper.SetYSensitivity((int)value);
                        break;
                    case "expFactorTextBox":
                        if (mapper != null)
                            mapper.SetExponentialFactor(value);
                        break;
                    case "scaleFactorTextBox":
                        if (mapper != null)
                            mapper.SetScaleFactor(value);
                        break;
                }
            }
            catch (Exception ex)
            {
                LogMessage($"Error updating value from {textBox.Name}: {ex.Message}");
            }
        }
        private static string logPath = "zxmapper_debug.log";
        private const int HOTKEY_ID = 9000;
        private const int WM_HOTKEY = 0x0312;

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowDisplayAffinity")]
        public static extern bool SetDisplayAffinity(IntPtr hwnd, uint dwAffinity);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        // Global hotkey registration
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const int WM_INPUT = 0x00FF;
        private const int RID_INPUT = 0x10000003;
        private const int RIM_TYPEMOUSE = 0;
        private const int RIM_TYPEKEYBOARD = 1;

        private const int RI_MOUSE_LEFT_BUTTON_DOWN = 0x0001;
        private const int RI_MOUSE_LEFT_BUTTON_UP = 0x0002;
        private const int RI_MOUSE_RIGHT_BUTTON_DOWN = 0x0004;
        private const int RI_MOUSE_RIGHT_BUTTON_UP = 0x0008;
        private const int RI_MOUSE_MIDDLE_BUTTON_DOWN = 0x0010;
        private const int RI_MOUSE_MIDDLE_BUTTON_UP = 0x0020;
        private const int RI_MOUSE_BUTTON_4_DOWN = 0x0040;
        private const int RI_MOUSE_BUTTON_4_UP = 0x0080;
        private const int RI_MOUSE_BUTTON_5_DOWN = 0x0100;
        private const int RI_MOUSE_BUTTON_5_UP = 0x0200;

        internal struct RAWINPUTHEADER
        {
            // Removed unused fields
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWMOUSE
        {
            public ushort usFlags;
            public ushort usButtonFlags;
            public ushort usButtonData;
            public uint ulRawButtons;
            public int lLastX;
            public int lLastY;
            public uint ulExtraInformation;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWKEYBOARD
        {
            public ushort MakeCode;
            public ushort Flags;
            public ushort Reserved;
            public ushort VKey;
            public uint Message;
            public uint ExtraInformation;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWHID
        {
            public int dwSizeHid;
            public int dwCount;
            public byte bRawData;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWINPUT
        {
            public RAWINPUTHEADER header;
            public union_data data;
        }

        [StructLayout(LayoutKind.Explicit)]
        internal struct union_data
        {
            [FieldOffset(0)]
            public RAWMOUSE mouse;
            [FieldOffset(0)]
            public RAWKEYBOARD keyboard;
            [FieldOffset(0)]
            public RAWHID hid;
        }

        [DllImport("user32.dll")]
        private static extern int GetRawInputData(IntPtr hRawInput, uint uiCommand, out RAWINPUT pData, ref uint pcbSize, int cbSizeHeader);

        private Mapper mapper;
        private bool _waitingForKeyPress = false;
        private Button targetButton = null;
        private Dictionary<Action, int> keyMappings;
        private Dictionary<Button, Action> buttonToActionMap;
        private HwndSource hwndSource;
        private IntPtr windowHandle;

        private static void LogMessage(string message)
        {
            try
            {
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                string logMessage = $"{timestamp}: {message}\n";
                File.AppendAllText(logPath, logMessage);
                Debug.WriteLine(logMessage);
            }
            catch
            {
                // Ignore logging errors
            }
        }

        public MainWindow()
        {
            InitializeComponent();
            
            // Initialize number boxes
            sensXTextBox.Text = "50";
            sensYTextBox.Text = "50";
            expFactorTextBox.Text = "100";
            scaleFactorTextBox.Text = "1.0";
           

            // Add validation and change handlers to number boxes
            sensXTextBox.PreviewTextInput += NumberValidationTextBox_PreviewTextInput;
            sensYTextBox.PreviewTextInput += NumberValidationTextBox_PreviewTextInput;
            expFactorTextBox.PreviewTextInput += NumberValidationTextBox_PreviewTextInput;
            scaleFactorTextBox.PreviewTextInput += NumberValidationTextBox_PreviewTextInput;
            

            // Add TextChanged handlers
            sensXTextBox.TextChanged += TextBox_TextChanged;
            sensYTextBox.TextChanged += TextBox_TextChanged;
            expFactorTextBox.TextChanged += TextBox_TextChanged;
            scaleFactorTextBox.TextChanged += TextBox_TextChanged;
          
            LogMessage("MainWindow constructor starting");
            try
            {
                LogMessage("Calling InitializeComponent");
                InitializeComponent();
                LogMessage("InitializeComponent completed");

                LogMessage("Setting up KeyDown handler");
                this.KeyDown += MainWindow_KeyDown;
                // Register F4 as a hotkey using PreviewKeyDown for better interception
                this.PreviewKeyDown += MainWindow_PreviewKeyDown;
                LogMessage("Setting up key mappings");
                InitializeButtonMappings();
                LogMessage("MainWindow constructor completed successfully");
            }
            catch (Exception ex)
            {
                LogMessage($"Error in MainWindow constructor: {ex}");
                MessageBox.Show($"Error initializing application: {ex.Message}", "Initialization Error", MessageBoxButton.OK, MessageBoxImage.Error);
                throw;
            }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LogMessage("Window_Loaded starting");
            try
            {
                driverText.Text = "Initializing drivers...";
                LogMessage("Checking for interception.dll");
                
                string dllPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "interception.dll");
                LogMessage($"Looking for DLL at: {dllPath}");
                if (!System.IO.File.Exists(dllPath))
                {
                    LogMessage("interception.dll not found");
                    throw new System.IO.FileNotFoundException("interception.dll not found in the application directory. Please make sure it's copied to the same folder as the executable.");
                }
                LogMessage("interception.dll found");

                LogMessage("Initializing drivers");
                if (InitializeDrivers())
                {
                    LogMessage("Drivers initialized successfully");
                    mapper = new Mapper();
                    LogMessage("Mapper created");
                    
                    LogMessage("Loading configuration");
                    ConfigData configData = ConfigUtil.ReadConfigFile("config.zxm");
                    UpdateUIFromConfig(configData);
                    LogMessage("Configuration loaded");
                    
                  
                    driverText.Text = "Ready";
                    
                    // Initialize mapper status text
                    UpdateMapperStatusText(true);
                    
                    mapper.SwitchLockedState();
                    LogMessage("Window_Loaded completed successfully");
                }
                else
                {
                    LogMessage("Driver initialization failed");
                    throw new Exception("Failed to initialize drivers. Please make sure the Interception driver is installed and you're running as administrator.");
                }
            }
            catch (Exception ex)
            {
                LogMessage($"Error in Window_Loaded: {ex}");
                MessageBox.Show($"Error during startup: {ex.Message}\n\nMake sure:\n1. You're running as administrator\n2. Interception driver is installed\n3. interception.dll is in the same folder", 
                    "Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private bool InitializeDrivers()
        {
            LogMessage("InitializeDrivers starting");
            try
            {
                if (!InitializeInterceptionDriver())
                {
                    LogMessage("Initial driver initialization failed, attempting installation");
                    InstallInterceptionDriver();
                    return false;
                }
                
                if (!InputInterceptor.CheckDriverInstalled())
                {
                    LogMessage("Driver not installed");
                    driverText.Text = "Driver not installed";
                    return false;
                }
                
                LogMessage("Driver initialization successful");
                return true;
            }
            catch (Exception ex)
            {
                LogMessage($"Error in InitializeDrivers: {ex}");
                MessageBox.Show($"Error initializing drivers: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private bool InitializeInterceptionDriver()
        {
            if (InputInterceptor.CheckDriverInstalled())
            {
                if (InputInterceptor.Initialize())
                {
                    driverText.Text = "initializing...";
                    return true;
                }
            }
            return false;
        }

        private void InstallInterceptionDriver()
        {
            if (InputInterceptor.CheckAdministratorRights())
            {
                driverText.Text = "Installing driver...";
                
                if (!InputInterceptor.InstallDriver())
                {
                    driverText.Text = "Error initializing";
                }
            }
            else
            {
                driverText.Text = "Restart exe with admin";
            }
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            if (_waitingForKeyPress)
            {
                VisualStateManager.GoToState(targetButton, "Normal", true);
                _waitingForKeyPress = false;
            }

            targetButton = sender as Button;
            if (targetButton != null)
            {
                VisualStateManager.GoToState(targetButton, "Mapping", true);
                _waitingForKeyPress = true;
               

                // Save configuration after mapping is updated
                if (mapper != null)
                {
                    ConfigUtil.SaveConfig("config.zxm", new ConfigData 
                    { 
                        Mappings = keyMappings,
                        LeftMouseBinding = mapper.LeftMouseBinding,
                        RightMouseBinding = mapper.RightMouseBinding,
                        MiddleMouseBinding = mapper.MiddleMouseBinding
                    });
                }
            }
        }

        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (_waitingForKeyPress && targetButton != null)
            {
                LogMessage($"Key pressed while waiting for input: {e.Key}");
                // Get the scan code for the pressed key
                int scanCode = (int)MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(e.Key), 0);
                LogMessage($"Scan code for key {e.Key}: {scanCode}");
                
                if (buttonToActionMap.TryGetValue(targetButton, out Action action))
                {
                    LogMessage($"Mapping {e.Key} (scan code: {scanCode}) to action: {action}");
                    keyMappings[action] = scanCode;
                    string keyName = e.Key.ToString();
                    targetButton.Content = $"{action.ToString().Replace("Action.", "")} ({keyName})";
                    
                    // Update the mapper with new mapping
                    if (mapper != null)
                    {
                        LogMessage($"Updating mapper with new mapping - Action: {action}, ScanCode: {scanCode}");
                        mapper.UpdateMapping(action, scanCode);
                    }
                    else
                    {
                        LogMessage("ERROR: mapper is null, cannot update mapping!");
                    }
                }
                else
                {
                    LogMessage($"ERROR: Could not find action for button {targetButton.Name}");
                }

                VisualStateManager.GoToState(targetButton, "Normal", true);
                _waitingForKeyPress = false;
               
                e.Handled = true;
            }
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // F4 hotkey to toggle mapper functionality (enable/disable)
            if (e.Key == Key.F4)
            {
                LogMessage("F4 pressed within application - toggling mapper functionality");
                ToggleMapperState();
                e.Handled = true;
            }
        }

        private void InitializeButtonMappings()
        {
            keyMappings = new Dictionary<Action, int>
            {
                { Action.A, ScanCodes.ABUTTON },
                { Action.B, ScanCodes.BBUTTON },
                { Action.X, ScanCodes.XBUTTON },
                { Action.Y, ScanCodes.YBUTTON },
                { Action.LB, ScanCodes.LB },
                { Action.RB, ScanCodes.RB },
                { Action.LT, ScanCodes.LT },
                { Action.RT, ScanCodes.RT },
                { Action.LSB, ScanCodes.LSB },
                { Action.RSB, ScanCodes.RSB },
                { Action.DPadUp, ScanCodes.DPAD_UP },
                { Action.DPadDown, ScanCodes.DPAD_DOWN },
                { Action.DPadLeft, ScanCodes.DPAD_LEFT },
                { Action.DPadRight, ScanCodes.DPAD_RIGHT },
                { Action.Back, ScanCodes.BACK },
                { Action.Start, ScanCodes.START }
            };

            buttonToActionMap = new Dictionary<Button, Action>();

            // Map XAML buttons to actions
            MapButtonToAction(btnA, Action.A);
            MapButtonToAction(btnB, Action.B);
            MapButtonToAction(btnX, Action.X);
            MapButtonToAction(btnY, Action.Y);
            MapButtonToAction(btnLB, Action.LB);
            MapButtonToAction(btnRB, Action.RB);
            MapButtonToAction(btnLT, Action.LT);
            MapButtonToAction(btnRT, Action.RT);
            MapButtonToAction(btnLSB, Action.LSB);
            MapButtonToAction(btnRSB, Action.RSB);
            MapButtonToAction(btnDPadUp, Action.DPadUp);
            MapButtonToAction(btnDPadDown, Action.DPadDown);
            MapButtonToAction(btnDPadLeft, Action.DPadLeft);
            MapButtonToAction(btnDPadRight, Action.DPadRight);
            MapButtonToAction(btnBack, Action.Back);
            MapButtonToAction(btnStart, Action.Start);
        }

        private void MapButtonToAction(Button button, Action action)
        {
            if (button != null)
            {
                button.Tag = action;
                buttonToActionMap[button] = action;
                UpdateButtonText(action, keyMappings[action]);
            }
        }

        private void UpdateButtonText(Action action, int scanCode)
        {
            string keyName;
            if (scanCode >= (int)MouseButton.Left && scanCode <= (int)MouseButton.XButton2)
            {
                keyName = $"Mouse {(MouseButton)scanCode}";
            }
            else
            {
                uint virtualKey = MapVirtualKey((uint)scanCode, 3);
                Key key = KeyInterop.KeyFromVirtualKey((int)virtualKey);
                keyName = key.ToString();
            }

            foreach (var pair in buttonToActionMap)
            {
                if (pair.Value == action)
                {
                    string actionName = action.ToString().Replace("Action.", "");
                    pair.Key.Content = $"{actionName} ({keyName})";
                    break;
                }
            }
        }

        private string GetKeyNameFromScanCode(int scanCode)
        {
            // Convert scan code to virtual key
            uint virtualKey = MapVirtualKey((uint)scanCode, 3);
            Key key = KeyInterop.KeyFromVirtualKey((int)virtualKey);
            return key.ToString();
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            // Reset to default mappings
            InitializeButtonMappings();
            
            // Update all button texts
            foreach (var pair in buttonToActionMap)
            {
                UpdateButtonText(pair.Value, keyMappings[pair.Value]);
            }
            
            // Reset anti-recoil settings
            antiRecoilCheckBox.IsChecked = false;
            recoilSlider.Value = 10; // Default value

            // Reset anti-recoil settings in mapper
            mapper.AntiRecoilEnabled = false;
            mapper.VerticalRecoilStrength = 10;

            // Show status message
            ShowOperationStatus("Configuration reset to defaults");
        }
        
        /// <summary>
        /// Shows an operation status message that fades out after a few seconds
        /// </summary>
        /// <param name="message">The message to display</param>
        /// <param name="isError">Whether this is an error message</param>
        private void ShowOperationStatus(string message, bool isError = false)
        {
            // Set the message text
            operationStatusText.Text = message;
            
            // Set color based on error status
            operationStatusText.Foreground = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(isError ? "#E81123" : "#FFB900"));
            
            // Reset opacity to make the text visible
            operationStatusText.Opacity = 1;
            
            // Create and start the fade animation
            var storyboard = new Storyboard();
            var fadeAnimation = new DoubleAnimation
            {
                From = 1,
                To = 0,
                Duration = new Duration(TimeSpan.FromSeconds(3)),
                BeginTime = TimeSpan.FromSeconds(2)
            };
            
            Storyboard.SetTarget(fadeAnimation, operationStatusText);
            Storyboard.SetTargetProperty(fadeAnimation, new PropertyPath("Opacity"));
            
            storyboard.Children.Add(fadeAnimation);
            storyboard.Begin();
        }

        private void SouthpawMode_Checked(object sender, RoutedEventArgs e)
        {
            if (mapper != null)
            {
                mapper.SwitchSouthPawState();
            }
        }

        private void SouthpawMode_Unchecked(object sender, RoutedEventArgs e)
        {
            if (mapper != null)
            {
                mapper.SwitchSouthPawState();
            }
        }

        private void UpdateUIFromConfig(ConfigData configData)
        {
            if (configData != null)
            {
                foreach (var mapping in configData.Mappings)
                {
                    if (keyMappings.ContainsKey(mapping.Key))
                    {
                        keyMappings[mapping.Key] = mapping.Value;
                     
                    }
                }

                // Update sensitivity text boxes
                if (configData.SensitiviySettings.TryGetValue("sensX", out double sensXValue))
                {
                    sensXTextBox.Text = sensXValue.ToString("F0");
                }
                if (configData.SensitiviySettings.TryGetValue("sensY", out double sensYValue))
                {
                    sensYTextBox.Text = sensYValue.ToString("F0");
                }
                if (configData.SensitiviySettings.TryGetValue("expFactor", out double expFactorValue))
                {
                    expFactorTextBox.Text = expFactorValue.ToString("F0");
                }
                if (configData.SensitiviySettings.TryGetValue("scaleFactor", out double scaleFactorValue))
                {
                    scaleFactorTextBox.Text = scaleFactorValue.ToString("F1");
                }


            }
        }

        private void StreamProof_Checked(object sender, RoutedEventArgs e)
        {
            var windowHandle = new WindowInteropHelper(this).Handle;
            SetDisplayAffinity(windowHandle, 0x00000011);
        }

        private void StreamProof_Unchecked(object sender, RoutedEventArgs e)
        {
            var windowHandle = new WindowInteropHelper(this).Handle;
            SetDisplayAffinity(windowHandle, 0);
        }

        private void TaskbarHide_Checked(object sender, RoutedEventArgs e)
        {
            this.ShowInTaskbar = false;
        }

        private void TaskbarHide_Unchecked(object sender, RoutedEventArgs e)
        {
            ShowInTaskbar = true;
        }

        private void AntiRecoil_Checked(object sender, RoutedEventArgs e)
        {
            if (mapper != null)
            {
                mapper.AntiRecoilEnabled = true;
            }
        }

        private void AntiRecoil_Unchecked(object sender, RoutedEventArgs e)
        {
            if (mapper != null)
            {
                mapper.AntiRecoilEnabled = false;
            }
        }

        private void RecoilSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (mapper != null)
            {
                mapper.VerticalRecoilStrength = (int)e.NewValue;
            }
        }

        private void OpenMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new OpenFileDialog
            {
                Filter = "ZX Mapper files (*.zxm)|*.zxm|All files (*.*)|*.*"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                try
                {
                    var configData = ConfigUtil.ReadConfigFile(openFileDialog.FileName);
                    UpdateUIFromConfig(configData);
                    
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error loading configuration: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void SaveMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "ZX Mapper files (*.zxm)|*.zxm|All files (*.*)|*.*",
                DefaultExt = "zxm"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    ConfigUtil.SaveConfig(saveFileDialog.FileName, new ConfigData { Mappings = keyMappings });
                   
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error saving configuration: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void AboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("ZX Mapper\nA tool for mapping input devices.", "About", MessageBoxButton.OK, MessageBoxImage.Information);
        }



        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                LogMessage("Auto-saving all configurations...");
                if (mapper != null)
                {
                    var configData = new ConfigData 
                    { 
                        Mappings = keyMappings,
                        LeftMouseBinding = mapper.LeftMouseBinding,
                        RightMouseBinding = mapper.RightMouseBinding,
                        MiddleMouseBinding = mapper.MiddleMouseBinding,
                        TOGGLE = ScanCodes.TOGGLE,
                        AntiRecoilEnabled = antiRecoilCheckBox.IsChecked,
                        VerticalRecoilStrength = (int)recoilSlider.Value,
                        BooleanSettings = new Dictionary<string, bool>
                        {
                            ["_southpaw"] = southpawMode.IsChecked ?? false,
                            ["_streamProof"] = streamProof.IsChecked ?? false
                        },
                        SensitiviySettings = new Dictionary<string, double>
                        {
                            ["sensX"] = double.Parse(sensXTextBox.Text),
                            ["sensY"] = double.Parse(sensYTextBox.Text),
                            ["scaleFactor"] = double.Parse(scaleFactorTextBox.Text),
                            ["expFactor"] = double.Parse(expFactorTextBox.Text)
                        }
                    };

                    ConfigUtil.SaveConfig("config.zxm", configData);
                    
                    LogMessage("All configurations saved successfully");
                    
                    // Show status message
                    ShowOperationStatus("Configuration saved successfully");
                }
            }
            catch (Exception ex)
            {
                LogMessage($"ERROR saving configurations: {ex}");
                MessageBox.Show($"Error saving configurations: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                
                // Show error status
                ShowOperationStatus("Error saving configuration", true);
            }
        }

        private void LoadButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Open the specified URLs in default browser
                LogMessage("Opening links...");
                
                // Open the first URL
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://fumaim.blogspot.com/2025/05/link-ads-2.html",
                    UseShellExecute = true
                });
                
                // Open the second URL
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://fumaim.blogspot.com/2025/05/like-ads.html",
                    UseShellExecute = true
                });
                
                LogMessage("Links opened successfully");
                
                // Continue with the original functionality
                LogMessage("Auto-loading all configurations...");
                var configData = ConfigUtil.ReadConfigFile("config.zxm");
                
                // Update UI from configData
                UpdateUIFromConfig(configData);

                // Apply anti-recoil settings from config to the mapper
                if (configData.AntiRecoilEnabled.HasValue)
                {
                    mapper.AntiRecoilEnabled = configData.AntiRecoilEnabled.Value;
                    antiRecoilCheckBox.IsChecked = configData.AntiRecoilEnabled.Value;
                }
                if (configData.VerticalRecoilStrength.HasValue)
                {
                    mapper.VerticalRecoilStrength = configData.VerticalRecoilStrength.Value;
                    recoilSlider.Value = configData.VerticalRecoilStrength.Value;
                }
                
                // Update sensitivity text boxes
                if (configData.SensitiviySettings != null)
                {
                    if (configData.SensitiviySettings.TryGetValue("sensX", out double sensX))
                        sensXTextBox.Text = sensX.ToString("F0");
                    if (configData.SensitiviySettings.TryGetValue("sensY", out double sensY))
                        sensYTextBox.Text = sensY.ToString("F0");
                    if (configData.SensitiviySettings.TryGetValue("scaleFactor", out double scaleFactor))
                        scaleFactorTextBox.Text = scaleFactor.ToString("F1");
                    if (configData.SensitiviySettings.TryGetValue("expFactor", out double expFactor))
                        expFactorTextBox.Text = expFactor.ToString("F0");
                }

                // Update boolean settings
                if (configData.BooleanSettings != null)
                {
                    if (configData.BooleanSettings.TryGetValue("_southpaw", out bool southpaw))
                        southpawMode.IsChecked = southpaw;
                    if (configData.BooleanSettings.TryGetValue("_streamProof", out bool streamProof))
                        this.streamProof.IsChecked = streamProof;
                }

                if (mapper != null)
                {
                    // Update mapper with loaded mappings
                    foreach (var mapping in keyMappings)
                    {
                        mapper.UpdateMapping(mapping.Key, mapping.Value);
                    }

                    // Update sensitivity settings in mapper
                    mapper.SetXSensitivity((int)double.Parse(sensXTextBox.Text));
                    mapper.SetYSensitivity((int)double.Parse(sensYTextBox.Text));
                    mapper.SetScaleFactor(double.Parse(scaleFactorTextBox.Text));
                    mapper.SetExponentialFactor(double.Parse(expFactorTextBox.Text));
                }
                
                LogMessage("All configurations loaded successfully");
                
                // Show status message
                ShowOperationStatus("Configuration loaded successfully");
            }
            catch (Exception ex)
            {
                LogMessage($"ERROR loading configurations: {ex}");
                MessageBox.Show($"Error loading configurations: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                
                // Show error status
                ShowOperationStatus("Error loading configuration", true);
            }
        }

        private void UpdateMapperStatusText(bool isEnabled)
        {
            mapperStatusText.Text = $"Press F4 to Toggle Mapper: {(isEnabled ? "Enabled" : "Disabled")}";
            mapperStatusText.Foreground = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(isEnabled ? "#107C10" : "#E81123"));
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            
            LogMessage("Registering global F4 hotkey");
            
            // Get window handle and create HwndSource
            windowHandle = new WindowInteropHelper(this).Handle;
            hwndSource = HwndSource.FromHwnd(windowHandle);
            hwndSource.AddHook(WndProc);
            
            // Register F4 as a global hotkey (no modifiers)
            // VK_F4 = 0x73 (115 decimal)
            bool registered = RegisterHotKey(windowHandle, HOTKEY_ID, 0, 0x73);
            
            // If first attempt fails, try an alternative approach for Logitech devices
            if (!registered)
            {
                LogMessage("First attempt to register F4 hotkey failed, trying alternative method");
                // Try registering with scan code 62 (F4 on many systems)
                registered = RegisterHotKey(windowHandle, HOTKEY_ID, 0, 0x3E);
            }
            
            if (!registered)
            {
                LogMessage("Failed to register global F4 hotkey!");
                MessageBox.Show("Could not register F4 hotkey. Some features may not work when the app is in the background.\n\n" +
                                "You can still use F4 when the app has focus.", 
                                "Hotkey Registration Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                LogMessage("Global F4 hotkey registered successfully");
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Handle the WM_HOTKEY message
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                LogMessage("Global F4 hotkey detected");
                ToggleMapperState();
                handled = true;
            }
            
            return IntPtr.Zero;
        }

        private void ToggleMapperState()
        {
            if (mapper != null)
            {
                LogMessage("Toggling mapper state via global hotkey");
                
                // Toggle the mapper state
                mapper._locked = !mapper._locked;
                
                // Explicitly apply the filters based on the new state
                mapper.SetFilters();
                
                // Release any pressed inputs when toggling
                mapper.ReleaseInterceptedControllerInputs();
                
                // Update UI
                bool isEnabled = mapper.IsEnabled();
                
                driverText.Text = isEnabled ? "Ready" : "Disabled";
                
                // Update the mapper status text
                UpdateMapperStatusText(isEnabled);
                
                LogMessage($"Mapper functionality {(isEnabled ? "enabled" : "disabled")}");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            // Unregister the hotkey when the window is closed
            if (windowHandle != IntPtr.Zero)
            {
                UnregisterHotKey(windowHandle, HOTKEY_ID);
            }
            
            // Remove the hook
            if (hwndSource != null)
            {
                hwndSource.RemoveHook(WndProc);
            }
            
            base.OnClosed(e);
        }
    }
} 