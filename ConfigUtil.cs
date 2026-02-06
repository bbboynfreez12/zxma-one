using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;

namespace zxmapper
{
    public class ConfigData
    {
        public Dictionary<Action, int> Mappings { get; set; } = new Dictionary<Action, int>();
        public Dictionary<string, bool> BooleanSettings { get; set; } = new Dictionary<string, bool>();
        public Dictionary<string, double> SensitiviySettings { get; set; } = new Dictionary<string, double>();
        public Action LeftMouseBinding { get; set; } = Action.RT;
        public Action RightMouseBinding { get; set; } = Action.LT;
        public Action MiddleMouseBinding { get; set; } = Action.DPadUp;
        public int TOGGLE;
        public bool? AntiRecoilEnabled { get; set; }
        public int? VerticalRecoilStrength { get; set; }
    }

    public class ConfigUtil
    {
        public static ConfigData ReadConfigFile(string filePath)
        {
            ConfigData configData = new ConfigData();

            if (!File.Exists(filePath))
            {
                using (StreamWriter file = new StreamWriter(filePath))
                {
                    foreach (Action action in Enum.GetValues(typeof(Action)))
                    {
                        configData.Mappings[action] = 0;
                        file.WriteLine($"{action}=0");
                    }

                    string[] booleanSettings = { "_southpaw", "_streamProof", "_enableAntiRecoil" };
                    foreach (var setting in booleanSettings)
                    {
                        if (setting == "_enableAntiRecoil")
                        {
                            file.WriteLine($"{setting}=true");
                            configData.BooleanSettings[setting] = true;
                        }
                        else
                        {
                            file.WriteLine($"{setting}=false");
                            configData.BooleanSettings[setting] = false;
                        }
                    }

                    //sensitivity settings
                    int sensX = 36;
                    int sensY = 36;
                    double scaleFactor = 70;
                    double expFactor = 105;
                    configData.SensitiviySettings["scaleFactor"] = scaleFactor;
                    configData.SensitiviySettings["expFactor"] = expFactor;
                    configData.SensitiviySettings["sensX"] = sensX;
                    configData.SensitiviySettings["sensY"] = sensY;
                    file.WriteLine($"sensX={sensX}");
                    file.WriteLine($"sensY={sensY}");
                    file.WriteLine($"scaleFactor={scaleFactor}");
                    file.WriteLine($"expFactor={expFactor}");
                    
                    // Anti-recoil settings for Warzone BO6
                    double antiRecoilVertical = 0.6;
                    double antiRecoilHorizontalShake = 0.1;
                    double antiRecoilRandomization = 0.1;
                    configData.SensitiviySettings["_antiRecoilVertical"] = antiRecoilVertical;
                    configData.SensitiviySettings["_antiRecoilHorizontalShake"] = antiRecoilHorizontalShake;
                    configData.SensitiviySettings["_antiRecoilRandomization"] = antiRecoilRandomization;
                    file.WriteLine($"_antiRecoilVertical={antiRecoilVertical}");
                    file.WriteLine($"_antiRecoilHorizontalShake={antiRecoilHorizontalShake}");
                    file.WriteLine($"_antiRecoilRandomization={antiRecoilRandomization}");

                    // Mouse button bindings
                    file.WriteLine($"LeftMouseBinding={configData.LeftMouseBinding}");
                    file.WriteLine($"RightMouseBinding={configData.RightMouseBinding}");
                    file.WriteLine($"MiddleMouseBinding={configData.MiddleMouseBinding}");

                    //toggle setting
                    configData.TOGGLE = 0x3E; // F4 key
                    file.WriteLine($"TOGGLE={configData.TOGGLE}");

                }

                return configData;
            }

            var lines = File.ReadAllLines(filePath);
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                var parts = line.Split('=');
                if (parts.Length != 2) continue;

                var key = parts[0].Trim();
                var value = parts[1].Trim();

                // Handle mouse button bindings
                if (key == "LeftMouseBinding" && Enum.TryParse<Action>(value, out Action leftBinding))
                {
                    configData.LeftMouseBinding = leftBinding;
                    continue;
                }
                if (key == "RightMouseBinding" && Enum.TryParse<Action>(value, out Action rightBinding))
                {
                    configData.RightMouseBinding = rightBinding;
                    continue;
                }
                if (key == "MiddleMouseBinding" && Enum.TryParse<Action>(value, out Action middleBinding))
                {
                    configData.MiddleMouseBinding = middleBinding;
                    continue;
                }

                if (key == "sensX")
                {
                    configData.SensitiviySettings["sensX"] = int.Parse(value);
                }
                else if (key == "sensY")
                {
                    configData.SensitiviySettings["sensY"] = int.Parse(value);
                }
                else if (key == "scaleFactor")
                {
                    configData.SensitiviySettings["scaleFactor"] = double.Parse(value);
                }
                else if (key == "expFactor")
                {
                    configData.SensitiviySettings["expFactor"] = double.Parse(value);
                }
                else if (key == "_antiRecoilVertical")
                {
                    configData.SensitiviySettings["_antiRecoilVertical"] = double.Parse(value);
                }
                else if (key == "_antiRecoilHorizontalShake")
                {
                    configData.SensitiviySettings["_antiRecoilHorizontalShake"] = double.Parse(value);
                }
                else if (key == "_antiRecoilRandomization")
                {
                    configData.SensitiviySettings["_antiRecoilRandomization"] = double.Parse(value);
                }
                else if (key == "AntiRecoilEnabled" && bool.TryParse(value, out bool recoilEnabled))
                {
                    configData.AntiRecoilEnabled = recoilEnabled;
                }
                else if (key == "VerticalRecoilStrength" && int.TryParse(value, out int recoilStrength))
                {
                    configData.VerticalRecoilStrength = recoilStrength;
                }
                else if (key == "TOGGLE")
                {
                    configData.TOGGLE = int.Parse(value);
                }
                else if (Enum.TryParse<Action>(key, out var action) && int.TryParse(value, out var keyCode))
                {
                    configData.Mappings[action] = keyCode;
                }
                else if (bool.TryParse(value, out var boolValue))
                {
                    configData.BooleanSettings[key] = boolValue;
                }
            }

            return configData;
        }

        public static void SaveConfig(string filePath, ConfigData configData)
        {
            try
            {
                using (StreamWriter file = new StreamWriter(filePath))
                {
                    // Save mouse button bindings first to ensure they're at the top
                    file.WriteLine($"LeftMouseBinding={configData.LeftMouseBinding}");
                    file.WriteLine($"RightMouseBinding={configData.RightMouseBinding}");
                    file.WriteLine($"MiddleMouseBinding={configData.MiddleMouseBinding}");

                    // Save other mappings
                    foreach (var mapping in configData.Mappings)
                    {
                        file.WriteLine($"{mapping.Key}={mapping.Value}");
                    }

                    // Save boolean settings
                    foreach (var setting in configData.BooleanSettings)
                    {
                        file.WriteLine($"{setting.Key}={setting.Value}");
                    }

                    // Save sensitivity settings
                    foreach (var setting in configData.SensitiviySettings)
                    {
                        file.WriteLine($"{setting.Key}={setting.Value}");
                    }

                    // Save toggle setting
                    file.WriteLine($"TOGGLE={configData.TOGGLE}");

                    // Save Anti-Recoil settings
                    if (configData.AntiRecoilEnabled.HasValue)
                    {
                        file.WriteLine($"AntiRecoilEnabled={configData.AntiRecoilEnabled.Value}");
                    }
                    if (configData.VerticalRecoilStrength.HasValue)
                    {
                        file.WriteLine($"VerticalRecoilStrength={configData.VerticalRecoilStrength.Value}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error saving configuration: {ex.Message}", "Error",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }
    }
}
