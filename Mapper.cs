using Nefarius.ViGEm.Client.Targets.Xbox360;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static interceptioncs;
using System.Reflection;
using System.IO;
using System.Windows.Input;
using System.Windows.Controls;
using System.Runtime.InteropServices;

namespace zxmapper
{
    public static class ScanCodes
    {
        // === Basic Movement Keys ===
        // Used for movement (WASD equivalent)
        public static int FORWARD { get; set; } = 0x11;   // W key
        public static int LEFT { get; set; } = 0x1E;      // A key
        public static int BACKWARDS { get; set; } = 0x1F; // S key
        public static int RIGHT { get; set; } = 0x20;     // D key
        // === Controller Face Buttons ===
        // Maps to A, B, X, Y on Xbox controller
        public static int ABUTTON { get; set; } = 0x25;   // K key
        public static int BBUTTON { get; set; } = 0x18;   // O key
        public static int XBUTTON { get; set; } = 0x26;   // L key
        public static int YBUTTON { get; set; } = 0x17;   // I key
        // === Controller Bumpers and Triggers ===
        public static int LB { get; set; } = 0x23;        // H key
        public static int RB { get; set; } = 0x15;        // Y key
        public static int LT { get; set; } = 0x24;        // J key
        public static int RT { get; set; } = 0x16;        // U key
        // === Controller Stick Buttons ===
        public static int LSB { get; set; } = 0x06;       // Z key
        public static int RSB { get; set; } = 0x14;       // T key
        // === D-Pad Directions ===
        public static int DPAD_UP { get; set; } = 0x0C;   // - key
        public static int DPAD_DOWN { get; set; } = 0x0D; // = key
        public static int DPAD_LEFT { get; set; } = 0x1A; // [ key
        public static int DPAD_RIGHT { get; set; } = 0x1B; // ] key
        // === Menu Buttons ===
        public static int BACK { get; set; } = 0x19;     // P key
        public static int START { get; set; } = 0x2C;    // Z key
        // === Mouse Button Toggle (Essential) ===
        public static int TOGGLE { get; set; } = 0x100;   // Toggle functionality
        // === System Keys (Essential for CTRL+ALT+DELETE functionality) ===
        public static int CTRL { get; set; } = 0x1D;      // Ctrl key
        public static int ALT { get; set; } = 0x38;       // Alt key
        public static int DELETE { get; set; } = 0x53;    // Delete key
        // === Additional Game Actions ===
        public static int RELOAD { get; set; } = 0x13;    // R key
        public static int XBUTTON5 { get; set; } = 0x05;  // M key
    }

    internal class Mapper
    {
        // --- NEW: Magnetism/Pull-to-Center parameters ---
        private bool _enableMagnetism = true;
        private double _magnetismStrength = 0.7; // Factor to reduce movement (0.5 = 50% reduction)
        private double _magnetismActivationThreshold = 1.5; // Raw mouse input units threshold for activation

        // --- Anti-Recoil parameters ---
        public bool AntiRecoilEnabled { get; set; } = false;
        public int VerticalRecoilStrength { get; set; } = 10;
        private bool _isFiring = false;

        private ViGEmClient _client;
        private IXbox360Controller _controller;
        private IntPtr _interceptionContext;
        private int device;
        private Stroke stroke;
        public bool _locked = false;
        private bool _southpaw;
        private bool _isContextBindedToMouse;
        // Constants for right stick snapping (commented out logic exists)
        private const int SnapValue = 12; // Value to snap RY to (in -128 to 127 range)
        enum DirectionStateX
        {
            None,
            Left,
            Right
        }
        enum DirectionStateY
        {
            None,
            Up,
            Down
        }
        private DirectionStateX _lastDirectionX = DirectionStateX.None;
        private DirectionStateY _lastDirectionY = DirectionStateY.None;
        // Reduce mouse reset delay from 15ms to 5ms for more responsive controller feel
        private int mouseResetDelay = 15;
        private double sensX;
        private double sensY;
        private double expFactor;
        private double scaleFactor;
        // --- Enhanced Aim Assist: Smoothing ---
        // Increase smoothing value for better aim assist behavior (makes it stickier, but check for lag)
        private const int smoothing = 12; // Increased from 8
        private int smoothIndex = 0;
        private double[] smoothedX = new double[smoothing];
        private double[] smoothedY = new double[smoothing];
        // EMA-based smoothing (O(1)) to replace weighted moving average inside the hot path
        private double _emaX = 0.0;
        private double _emaY = 0.0;
        // Alpha in [0,1]; higher = more responsive, lower = smoother
        private double _emaAlpha = 0.25;
        // --- Cap Factor for Mouse Movement ---
        private int capFactor = 350;
        // --- Enhanced Aim Assist: Micro-movement parameters ---
        private bool _enableMicroMovement = true;
        private double _microMovementAmount = 50.0; // Controller units for jiggle magnitude
        private double _microMovementSpeed = 0.5;   // Factor for jiggle frequency
        private double _microMovementActivationThreshold = 2.0; // Raw mouse input units threshold
        // --- Enhanced Left Stick Movement ---
        private double _leftStickTargetX = 0.0; // Target value between -1.0 and 1.0
        private double _leftStickTargetY = 0.0; // Target value between -1.0 and 1.0
        private double _leftStickCurrentX = 0.0; // Current interpolated value
        private double _leftStickCurrentY = 0.0; // Current interpolated value
        private const double LEFT_STICK_ACCELERATION = 5.0; // Units per second squared (adjust)
        private const double LEFT_STICK_DECELERATION = 8.0; // Units per second squared (adjust)
        private const double LEFT_STICK_MAX_SPEED = 1.0; // Units per second
        private DateTime _lastLeftStickUpdateTime = DateTime.Now; // For delta time calculation
        private bool _leftStickNeedsUpdate = true; // Flag to trigger updates in the inactivity loop

        Xbox360Axis currAxisMoveX = Xbox360Axis.LeftThumbX;
        Xbox360Axis currAxisMoveY = Xbox360Axis.LeftThumbY;
        Xbox360Axis currAxisMouseX = Xbox360Axis.RightThumbX;
        Xbox360Axis currAxisMouseY = Xbox360Axis.RightThumbY;
        private DateTime _lastMouseMoveTime = DateTime.Now;
        KeyStroke _currKeystroke;
        private int _keyboardDevice;
        private bool firstTimeSetup = true;
        // Filters
        ushort mouseFilterInit = (ushort)(FilterMouseState.All | FilterMouseState.MouseWheel);
        ushort keyboardFilterInit = (ushort)(FilterKeyState.All);
        private Action _leftMouseBinding = Action.RT;  // Default: Left Mouse -> Right Trigger
        private Action _rightMouseBinding = Action.LT; // Default: Right Mouse -> Left Trigger
        private Action _middleMouseBinding = Action.None; // Default: Middle Mouse -> None
        // Public properties to access mouse bindings
        public Action LeftMouseBinding
        {
            get { return _leftMouseBinding; }
            private set { _leftMouseBinding = value; }
        }
        public Action RightMouseBinding
        {
            get { return _rightMouseBinding; }
            private set { _rightMouseBinding = value; }
        }
        public Action MiddleMouseBinding
        {
            get { return _middleMouseBinding; }
            private set { _middleMouseBinding = value; }
        }
        public double scaleInfluence { get; private set; }

        private Dictionary<Button, Action> buttonToActionMap = new Dictionary<Button, Action>();

        public Mapper()
        {
            // Set optimized values for CoD Black Ops and Warzone
            sensX = 35; // Lower for better precision with aim assist
            sensY = 35; // Lower for better precision with aim assist
            expFactor = 60; // Lower for better precision when tracking (decreased from 65)
            scaleFactor = 75; // Higher for faster turning
            LoadConfiguration("config.zxm");
            Initialize();
        }

        public void Initialize()
        {
            InitializeVigem();
            InitializeInterception();
            SetMapperAxis();
            Task.Run(() => zxmapperTask());
            Task.Run(() => CheckForMouseInactivity()); // This now also handles left stick updates
        }

        private void InitializeVigem()
        {
            _client = new ViGEmClient();
            _controller = _client.CreateXbox360Controller();
            _controller.Connect();
        }

        private void InitializeInterception()
        {
            string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "interception.dll");
            if (!File.Exists(dllPath))
            {
                throw new FileNotFoundException("interception.dll not found. Please ensure it's in the same directory as the executable.");
            }
            try
            {
                _interceptionContext = interception_create_context();
                // Use broader filter settings for better Logitech compatibility
                interception_set_filter(_interceptionContext, interception_is_mouse, (ushort)FilterMouseState.All);
                interception_set_filter(_interceptionContext, interception_is_keyboard, (ushort)FilterKeyState.All);
            }
            catch (DllNotFoundException ex)
            {
                throw new Exception("Failed to load interception.dll. Please install the Interception driver first.", ex);
            }
        }

        public void SetContextToggle(bool bln)
        {
            _isContextBindedToMouse = bln;
        }

        public void SetMapperAxis()
        {
            // Mouse always controls right stick, WASD always controls left stick
            currAxisMouseX = Xbox360Axis.RightThumbX;
            currAxisMouseY = Xbox360Axis.RightThumbY;
            currAxisMoveX = Xbox360Axis.LeftThumbX;
            currAxisMoveY = Xbox360Axis.LeftThumbY;
        }

        public void SwitchSouthPawState()
        {
            _southpaw = !_southpaw;
        }

        private bool _keyLeft = false;
        private bool _keyRight = false;
        private bool _keyUp = false;
        private bool _keyDown = false;
        private bool _leftMouseDown = false;
        private bool _rightMouseDown = false;
        private bool _keyCtrl = false;
        private bool _keyAlt = false;
        private bool _keyDelete = false;
        // Added controller button state tracking
        private bool _keyRSB = false;   // Right Stick Button
        private bool _keyLSB = false;   // Left Stick Button
        private bool _keyRB = false;    // Right Bumper
        private bool _keyRT = false;    // Right Trigger
        private bool _keyLB = false;    // Left Bumper
        private bool _keyLT = false;    // Left Trigger
        private bool _keyY = false;     // Y Button
        private bool _keyA = false;     // A Button
        private bool _keyX = false;     // X Button
        private bool _keyB = false;     // B Button
        private bool _keyDPadUp = false;
        private bool _keyDPadDown = false;
        private bool _keyDPadLeft = false;
        private bool _keyDPadRight = false;
        private bool _keyBack = false;  // Back Button
        private bool _keyStart = false; // Start Button

        public void SetFilters()
        {
            // For Logitech mice, we need to ensure we're capturing all mouse inputs
            ushort mouseFilter = _locked ? (ushort)(FilterMouseState.Button5Down | FilterMouseState.MouseWheel) : (ushort)FilterMouseState.All;
            ushort keyboardFilter = _locked ? (ushort)FilterKeyState.None : keyboardFilterInit;
            try
            {
                interception_set_filter(_interceptionContext, interception_is_mouse, mouseFilter);
                interception_set_filter(_interceptionContext, interception_is_keyboard, keyboardFilter);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error setting filters: {ex.Message}");
            }
        }

        public void ReleaseFilters()
        {
            ushort mouseFilter = (ushort)(FilterMouseState.None);
            ushort keyboardFilter = (ushort)FilterKeyState.None;
            interception_set_filter(_interceptionContext, interception_is_mouse, mouseFilter);
            interception_set_filter(_interceptionContext, interception_is_keyboard, keyboardFilter);
        }

        // --- Enhanced Aim Assist: Modified Exponential Mapping ---
        private double ExponentialMapping(double value, double exponent, double scale)
        {
            // Modified to better simulate console aim assist behavior
            // This provides a lower acceleration curve for small movements (better precision)
            // And higher acceleration for faster movements (better turning)
            double absValue = Math.Abs(value);
            // Increase thresholdValue for a larger aim assist zone (stickier feel for small movements)
            double thresholdValue = 8.0; // Increased from 4.0
            double result;
            if (absValue < thresholdValue)
            {
                // Slow, precise movements - LESS acceleration for stickier feel
                // Decrease the multiplier for the linear part inside the threshold
                result = scale * 0.6 * absValue; // Decreased from 0.8, e.g., to 0.6
            }
            else
            {
                // Fast, turning movements - apply exponential curve for quick turns
                // Consider keeping the exponent relatively low
                result = scale * (Math.Pow(absValue - thresholdValue, exponent) + (thresholdValue * 0.6)); // Match the multiplier above
            }
            return Math.Sign(value) * result;
        }

        private void zxmapperTask()
        {
            try
            {
                while (interception_receive(_interceptionContext, device = interception_wait(_interceptionContext), ref stroke, 1) > 0)
                {
                    if (interception_is_mouse(device) == 1)
                    {
                        MouseStroke mouseStroke = (MouseStroke)stroke;
                        // Special handling for Logitech mice - they often need pass-through for certain states
                        bool isLogitech = IsLogitechMouse(device);
                        if (isLogitech && ShouldPassThroughLogitechEvent(mouseStroke))
                        {
                            byte[] strokeBytes = getBytes(mouseStroke);
                            interception_send(_interceptionContext, device, strokeBytes, 1);
                            continue;
                        }
                        // Pass through scroll wheel events
                        if (mouseStroke.rolling != 0)
                        {
                            byte[] strokeBytes = getBytes(mouseStroke);
                            interception_send(_interceptionContext, device, strokeBytes, 1);
                            continue;
                        }
                        if (((mouseStroke.state & (ushort)ScanCodes.TOGGLE) != 0))
                        {
                            SwitchLockedState();
                            SetFilters();
                        }
                        // Enhanced mouse movement calculation with better precision
                        double scaledX = mouseStroke.x * sensX;
                        double scaledY = mouseStroke.y * sensY;
                        if (_enableMagnetism && _rightMouseDown) // Only active when ADS is held
                        {
                            double rawMouseMagnitude = Math.Sqrt(mouseStroke.x * mouseStroke.x + mouseStroke.y * mouseStroke.y);
                            if (rawMouseMagnitude < _magnetismActivationThreshold)
                            {
                                // Apply the magnetism effect by reducing the scaled movement
                                scaledX *= _magnetismStrength;
                                scaledY *= _magnetismStrength;
                                // Optional: Add a tiny bias towards zero for even stickier feel
                                // if (Math.Abs(scaledX) < 0.1) scaledX = 0;
                                // if (Math.Abs(scaledY) < 0.1) scaledY = 0;
                            }
                        }
                        // --- Enhanced Aim Assist: Improved exponential mapping ---
                        double expScaledX = ExponentialMapping(scaledX, expFactor / 100 /*exponent*/, scaleFactor / 100 /*scale*/);
                        double expScaledY = ExponentialMapping(scaledY, expFactor / 100 /*exponent*/, scaleFactor / 100 /*scale*/);
                        // --- Enhanced Aim Assist: EMA smoothing (O(1)) ---
                        _emaX = _emaAlpha * expScaledX + (1.0 - _emaAlpha) * _emaX;
                        _emaY = _emaAlpha * expScaledY + (1.0 - _emaAlpha) * _emaY;
                        double averageX = _emaX;
                        double averageY = _emaY;
                        // Dynamic cap factor based on movement speed and scale factor
                        double movementMagnitude = Math.Sqrt(averageX * averageX + averageY * averageY);
                        // Modified for better acceleration curve similar to Xbox
                        double dynamicCapFactor = Math.Min(capFactor,
                            capFactor * (1.0 + (movementMagnitude / 500.0) * scaleInfluence));
                        if (movementMagnitude > 100 && movementMagnitude < 300)
                        {
                            // Apply additional stickiness for medium-speed movements
                            averageX *= 1.1; // Slightly amplify horizontal movement
                            averageY *= 1.1; // Slightly amplify vertical movement
                        }
                        else if (movementMagnitude >= 300)
                        {
                            // Reduce stickiness for very fast movements to prevent overshooting
                            averageX *= 0.95;
                            averageY *= 0.95;
                        }
                        // Apply smoothed capping
                        averageX = Math.Max(Math.Min(averageX, dynamicCapFactor), -dynamicCapFactor);
                        averageY = Math.Max(Math.Min(averageY, dynamicCapFactor), -dynamicCapFactor);
                        // Convert to controller values with improved precision
                        short joystickX = (short)(averageX * 32767 / dynamicCapFactor);
                        short joystickY = (short)(averageY * 32767 / -dynamicCapFactor);
                        // Ensure values stay within valid range
                        joystickX = (short)Math.Max(Math.Min((int)joystickX, 32767), -32767);
                        joystickY = (short)Math.Max(Math.Min((int)joystickY, 32767), -32767);
                        // Implement Anti-Recoil System for Warzone BO6
                        if (_isFiring && AntiRecoilEnabled)
                        {
                            joystickY -= (short)(VerticalRecoilStrength * 100);
                            joystickY = (short)Math.Max(Math.Min((int)joystickY, 32767), -32767);
                        }
                      
                        // Implement Micro-Movement Logic
                        if (_enableMicroMovement && _rightMouseDown)
                        {
                            double rawMouseMagnitude = Math.Sqrt(mouseStroke.x * mouseStroke.x + mouseStroke.y * mouseStroke.y);
                            if (rawMouseMagnitude < _microMovementActivationThreshold)
                            {
                                long timeMs = DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond;
                                short offsetX = (short)(Math.Sin(timeMs * _microMovementSpeed * 0.001) * _microMovementAmount);
                                short offsetY = (short)(Math.Cos(timeMs * _microMovementSpeed * 0.001) * _microMovementAmount);
                                joystickX += offsetX;
                                joystickY += offsetY;
                                // Re-clamp joystick values after micro-movement
                                joystickX = (short)Math.Max(Math.Min((int)joystickX, 32767), -32767);
                                joystickY = (short)Math.Max(Math.Min((int)joystickY, 32767), -32767);
                            }
                        }
                    
                        _lastMouseMoveTime = DateTime.Now;
                        // Handle mouse buttons with improved state tracking
                        if ((mouseStroke.state & 1) != 0)  // Left mouse button down
                        {
                            if (!_leftMouseDown) // Only trigger if not already down
                            {
                                _leftMouseDown = true;
                                HandleMouseAction(_leftMouseBinding, true);
                            }
                        }
                        else if ((mouseStroke.state & 2) != 0)  // Left mouse button up
                        {
                            if (_leftMouseDown) // Only trigger if was down
                            {
                                _leftMouseDown = false;
                                HandleMouseAction(_leftMouseBinding, false);
                            }
                        }
                        if ((mouseStroke.state & 4) != 0)  // Right mouse button down
                        {
                            if (!_rightMouseDown) // Only trigger if not already down
                            {
                                _rightMouseDown = true;
                                HandleMouseAction(_rightMouseBinding, true);
                            }
                        }
                        else if ((mouseStroke.state & 8) != 0)  // Right mouse button up
                        {
                            if (_rightMouseDown) // Only trigger if was down
                            {
                                _rightMouseDown = false;
                                HandleMouseAction(_rightMouseBinding, false);
                            }
                        }
                        if ((mouseStroke.state & 16) != 0)  // Middle mouse button down
                        {
                            HandleMouseAction(_middleMouseBinding, true);
                        }
                        else if ((mouseStroke.state & 32) != 0)  // Middle mouse button up
                        {
                            HandleMouseAction(_middleMouseBinding, false);
                        }
                        _controller.SetAxisValue(currAxisMouseX, joystickX);
                        _controller.SetAxisValue(currAxisMouseY, joystickY);
                        UpdateMouseState();
                    }
                    else if (interception_is_keyboard(device) == 1)
                    {
                        if (firstTimeSetup)
                        {
                            _keyboardDevice = device;
                            firstTimeSetup = false;
                        }
                        KeyStroke keyStroke = (KeyStroke)stroke;
                        _currKeystroke = keyStroke;
                        int code = keyStroke.code;
                        bool isKeyDown = keyStroke.state == 0;
                        // First check if we need to pass the keystroke through to the system
                        bool handled = false;
                        // --- Enhanced Left Stick Movement: Update Target Values ---
                        // Handle only the keys defined in ScanCodes
                        if (code == ScanCodes.FORWARD)
                        {
                            _keyUp = isKeyDown;
                            if (isKeyDown)
                            {
                                _lastDirectionY = DirectionStateY.Up;
                                _leftStickTargetY = 1.0; // Set target towards up
                            }
                            else if (_lastDirectionY == DirectionStateY.Up) // Key released
                            {
                                // Determine new target based on other held keys
                                if (_keyDown) _leftStickTargetY = -1.0;
                                else _leftStickTargetY = 0.0; // Stop if no vertical keys held

                                // Update _lastDirectionY logic as before if needed for precedence
                                if (!_keyDown) _lastDirectionY = DirectionStateY.None;
                                else _lastDirectionY = DirectionStateY.Down;
                            }
                            _leftStickNeedsUpdate = true; // Signal that stick value needs recalculation
                            handled = true;
                        }
                        else if (code == ScanCodes.BACKWARDS)
                        {
                            _keyDown = isKeyDown;
                            if (isKeyDown)
                            {
                                _lastDirectionY = DirectionStateY.Down;
                                _leftStickTargetY = -1.0; // Set target towards down
                            }
                            else if (_lastDirectionY == DirectionStateY.Down) // Key released
                            {
                                if (_keyUp) _leftStickTargetY = 1.0;
                                else _leftStickTargetY = 0.0; // Stop if no vertical keys held

                                if (!_keyUp) _lastDirectionY = DirectionStateY.None;
                                else _lastDirectionY = DirectionStateY.Up;
                            }
                            _leftStickNeedsUpdate = true;
                            handled = true;
                        }
                        else if (code == ScanCodes.LEFT)
                        {
                            _keyLeft = isKeyDown;
                            if (isKeyDown)
                            {
                                _lastDirectionX = DirectionStateX.Left;
                                _leftStickTargetX = -1.0; // Set target towards left
                            }
                            else if (_lastDirectionX == DirectionStateX.Left) // Key released
                            {
                                if (_keyRight) _leftStickTargetX = 1.0;
                                else _leftStickTargetX = 0.0; // Stop if no horizontal keys held

                                if (!_keyRight) _lastDirectionX = DirectionStateX.None;
                                else _lastDirectionX = DirectionStateX.Right;
                            }
                            _leftStickNeedsUpdate = true;
                            handled = true;
                        }
                        else if (code == ScanCodes.RIGHT)
                        {
                            _keyRight = isKeyDown;
                            if (isKeyDown)
                            {
                                _lastDirectionX = DirectionStateX.Right;
                                _leftStickTargetX = 1.0; // Set target towards right
                            }
                            else if (_lastDirectionX == DirectionStateX.Right) // Key released
                            {
                                if (_keyLeft) _leftStickTargetX = -1.0;
                                else _leftStickTargetX = 0.0; // Stop if no horizontal keys held

                                if (!_keyLeft) _lastDirectionX = DirectionStateX.None;
                                else _lastDirectionX = DirectionStateX.Left;
                            }
                            _leftStickNeedsUpdate = true;
                            handled = true;
                        }
                        // --- End Enhanced Left Stick Movement ---
                        else if (code == ScanCodes.ABUTTON) { _keyA = isKeyDown; handled = true; }
                        else if (code == ScanCodes.BBUTTON) { _keyB = isKeyDown; handled = true; }
                        else if (code == ScanCodes.XBUTTON) { _keyX = isKeyDown; handled = true; }
                        else if (code == ScanCodes.YBUTTON) { _keyY = isKeyDown; handled = true; }
                        else if (code == ScanCodes.LB) { _keyLB = isKeyDown; handled = true; }
                        else if (code == ScanCodes.RB) { _keyRB = isKeyDown; handled = true; }
                        else if (code == ScanCodes.LT) { _keyLT = isKeyDown; handled = true; }
                        else if (code == ScanCodes.RT) { _keyRT = isKeyDown; handled = true; }
                        else if (code == ScanCodes.LSB) { _keyLSB = isKeyDown; handled = true; }
                        else if (code == ScanCodes.RSB) { _keyRSB = isKeyDown; handled = true; }
                        else if (code == ScanCodes.DPAD_UP) { _keyDPadUp = isKeyDown; handled = true; }
                        else if (code == ScanCodes.DPAD_DOWN) { _keyDPadDown = isKeyDown; handled = true; }
                        else if (code == ScanCodes.DPAD_LEFT) { _keyDPadLeft = isKeyDown; handled = true; }
                        else if (code == ScanCodes.DPAD_RIGHT) { _keyDPadRight = isKeyDown; handled = true; }
                        else if (code == ScanCodes.BACK) { _keyBack = isKeyDown; handled = true; }
                        else if (code == ScanCodes.START) { _keyStart = isKeyDown; handled = true; }
                        else if (code == ScanCodes.CTRL) { _keyCtrl = isKeyDown; handled = true; }
                        else if (code == ScanCodes.ALT) { _keyAlt = isKeyDown; handled = true; }
                        else if (code == ScanCodes.DELETE) { _keyDelete = isKeyDown; handled = true; }
                        else if (code == ScanCodes.TOGGLE)
                        {
                            if (isKeyDown)
                            {
                                SwitchLockedState();
                                SetFilters();
                            }
                            handled = true;
                        }
                        // If not handled, pass through to the system
                        if (!handled)
                        {
                            byte[] strokeBytes = getBytes(keyStroke);
                            interception_send(_interceptionContext, device, strokeBytes, 1);
                        }
                        // Special check for CTRL+ALT+DELETE
                        if (_keyCtrl && _keyAlt && _keyDelete)
                        {
                            SwitchLockedState();
                            SetFilters();
                        }
                        // Update controller state with all current key states (for buttons/triggers)
                        UpdateControllerState();
                        // --- Enhanced Left Stick Movement: Removed direct axis reset calls ---
                        // CheckForAxisResetX(); // Removed - handled by UpdateLeftStickWithSmoothing
                        // CheckForAxisResetY(); // Removed - handled by UpdateLeftStickWithSmoothing
                        // --- End Enhanced Left Stick Movement ---
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error in zxmapperTask: {ex.Message}");
                ReleaseFilters();
            }
        }

        // --- Enhanced Left Stick Movement: New Smooth Update Method ---
        private void UpdateLeftStickWithSmoothing()
        {
            if (!_leftStickNeedsUpdate) return; // Skip if no change is needed

            DateTime now = DateTime.Now;
            double deltaTime = (now - _lastLeftStickUpdateTime).TotalSeconds;
            _lastLeftStickUpdateTime = now;

            if (deltaTime > 0.1) deltaTime = 0.1; // Cap deltaTime to prevent large jumps

            // --- Update X Axis ---
            double deltaX = _leftStickTargetX - _leftStickCurrentX;
            double directionX = Math.Sign(deltaX);
            double distanceX = Math.Abs(deltaX);

            // Determine acceleration (or deceleration if moving towards target)
            double accelX = LEFT_STICK_ACCELERATION;
            if (directionX != Math.Sign(_leftStickCurrentX) && _leftStickCurrentX != 0)
            {
                // Decelerate if changing direction or stopping
                accelX = LEFT_STICK_DECELERATION;
            }

            // Calculate velocity change
            double velocityChangeX = accelX * deltaTime * directionX;
            double velocityChangeMagnitudeX = Math.Abs(velocityChangeX);

            // Apply velocity change, but don't overshoot the target
            if (velocityChangeMagnitudeX >= distanceX)
            {
                // Snap to target if change is larger than remaining distance
                _leftStickCurrentX = _leftStickTargetX;
            }
            else
            {
                _leftStickCurrentX += velocityChangeX;
                // Clamp speed
                if (Math.Abs(_leftStickCurrentX) > LEFT_STICK_MAX_SPEED)
                {
                    _leftStickCurrentX = Math.Sign(_leftStickCurrentX) * LEFT_STICK_MAX_SPEED;
                }
            }

            // --- Update Y Axis --- (Same logic as X)
            double deltaY = _leftStickTargetY - _leftStickCurrentY;
            double directionY = Math.Sign(deltaY);
            double distanceY = Math.Abs(deltaY);

            double accelY = LEFT_STICK_ACCELERATION;
            if (directionY != Math.Sign(_leftStickCurrentY) && _leftStickCurrentY != 0)
            {
                accelY = LEFT_STICK_DECELERATION;
            }

            double velocityChangeY = accelY * deltaTime * directionY;
            double velocityChangeMagnitudeY = Math.Abs(velocityChangeY);

            if (velocityChangeMagnitudeY >= distanceY)
            {
                _leftStickCurrentY = _leftStickTargetY;
            }
            else
            {
                _leftStickCurrentY += velocityChangeY;
                if (Math.Abs(_leftStickCurrentY) > LEFT_STICK_MAX_SPEED)
                {
                    _leftStickCurrentY = Math.Sign(_leftStickCurrentY) * LEFT_STICK_MAX_SPEED;
                }
            }

            // Convert to controller range and set axis value
            short controllerX = (short)(_leftStickCurrentX * 32767);
            short controllerY = (short)(_leftStickCurrentY * 32767);

            // Clamp to valid range (redundant with *32767 but safe)
            controllerX = (short)MathHelper.Clamp(controllerX, (short)-32767, (short)32767);
            controllerY = (short)MathHelper.Clamp(controllerY, (short)-32767, (short)32767);

            _controller.SetAxisValue(currAxisMoveX, controllerX);
            _controller.SetAxisValue(currAxisMoveY, controllerY);

            // Determine if further updates are needed
            _leftStickNeedsUpdate = !(_leftStickCurrentX == _leftStickTargetX && _leftStickCurrentY == _leftStickTargetY);
        }
        // --- End Enhanced Left Stick Movement ---

        private void UpdateControllerState()
        {
            // Handle CTRL+ALT+DELETE special case
            if (_keyCtrl && _keyAlt && _keyDelete)
            {
                SwitchLockedState();
                SetFilters();
            }
            // === Face Buttons ===
            // A Button
            _controller.SetButtonState(Xbox360Button.A, _keyA);
            // B Button
            _controller.SetButtonState(Xbox360Button.B, _keyB);
            // X Button
            _controller.SetButtonState(Xbox360Button.X, _keyX);
            // Y Button
            _controller.SetButtonState(Xbox360Button.Y, _keyY);
            // === D-Pad ===
            _controller.SetButtonState(Xbox360Button.Up, _keyDPadUp);
            _controller.SetButtonState(Xbox360Button.Down, _keyDPadDown);
            _controller.SetButtonState(Xbox360Button.Left, _keyDPadLeft);
            _controller.SetButtonState(Xbox360Button.Right, _keyDPadRight);
            // === Shoulder Buttons ===
            _controller.SetButtonState(Xbox360Button.LeftShoulder, _keyLB);
            _controller.SetButtonState(Xbox360Button.RightShoulder, _keyRB);
            // === Thumb Stick Buttons ===
            _controller.SetButtonState(Xbox360Button.LeftThumb, _keyLSB);
            _controller.SetButtonState(Xbox360Button.RightThumb, _keyRSB);
            // === Menu Buttons ===
            _controller.SetButtonState(Xbox360Button.Back, _keyBack);
            _controller.SetButtonState(Xbox360Button.Start, _keyStart);
            // === Trigger Buttons ===
            // Left Trigger
            if (_keyLT)
            {
                _controller.SetSliderValue(Xbox360Slider.LeftTrigger, byte.MaxValue);
            }
            else if (!_keyLT && !_rightMouseDown)
            {
                _controller.SetSliderValue(Xbox360Slider.LeftTrigger, byte.MinValue);
            }
            // Right Trigger
            if (_keyRT)
            {
                _controller.SetSliderValue(Xbox360Slider.RightTrigger, byte.MaxValue);
            }
            else if (!_keyRT && !_leftMouseDown)
            {
                _controller.SetSliderValue(Xbox360Slider.RightTrigger, byte.MinValue);
            }
        }

        void UpdateMouseState()
        {
            // Handle left mouse button
            if (_leftMouseDown)
            {
                HandleMouseAction(_leftMouseBinding, true);
            }
            else
            {
                HandleMouseAction(_leftMouseBinding, false);
            }
            // Handle right mouse button
            if (_rightMouseDown)
            {
                HandleMouseAction(_rightMouseBinding, true);
            }
            else
            {
                HandleMouseAction(_rightMouseBinding, false);
            }
        }

        // --- Enhanced Left Stick Movement: Obsolete Methods (kept for reference, but not called) ---
        void CheckForAxisResetY()
        {
            short value = 0;
            if (_lastDirectionY == DirectionStateY.None)
            {
                value = 0;
            }
            else if (_keyDown && _keyUp)
            {
                value = 0;
            }
            else
            {
                if (_lastDirectionY == DirectionStateY.Up)
                {
                    value = 32767;
                }
                else if (_lastDirectionY == DirectionStateY.Down)
                {
                    value = -32767;
                }
            }
            _controller.SetAxisValue(currAxisMoveY, value);
        }

        void CheckForAxisResetX()
        {
            short value = 0;
            if (_lastDirectionX == DirectionStateX.None)
            {
                value = 0;
            }
            else if (_keyLeft && _keyRight)
            {
                value = 0;
            }
            else
            {
                if (_lastDirectionX == DirectionStateX.Right)
                {
                    value = 32767;
                }
                else if (_lastDirectionX == DirectionStateX.Left)
                {
                    value = -32767;
                }
            }
            _controller.SetAxisValue(currAxisMoveX, value);
        }
        // --- End Obsolete Methods ---

        // --- Enhanced Left Stick Movement: Modified Inactivity Loop ---
        public void CheckForMouseInactivity()
        {
            while (true)
            {
                // --- Existing Mouse Inactivity Logic ---
                if (((DateTime.Now - _lastMouseMoveTime).TotalMilliseconds > mouseResetDelay))
                {
                    _controller.SetAxisValue(currAxisMouseX, 0);
                    // Reset Y if neither left mouse (firing/anti-recoil) nor right mouse (typically ADS) is held.
                    if (!_leftMouseDown && !_rightMouseDown)
                    {
                        _controller.SetAxisValue(currAxisMouseY, 0);
                    }
                }
                // --- END Existing Mouse Inactivity Logic ---

                // --- NEW: Update Left Stick Smoothly ---
                UpdateLeftStickWithSmoothing();
                // --- END NEW ---

                // Reduced wait time for more responsive reset/update
                Task.Delay(1).Wait(); // 1ms delay is fine for ~60-100Hz update rate
            }
        }
        // --- End Enhanced Left Stick Movement ---

        public void Cleanup()
        {
            interception_destroy_context(_interceptionContext);
            _controller.Disconnect();
            _client.Dispose();
        }

        public void SetXSensitivity(int value)
        {
            sensX = value;
        }

        public void SetYSensitivity(int value)
        {
            sensY = value;
        }

        public void SetExponentialFactor(double value)
        {
            expFactor = value;
        }

        public void SetScaleFactor(double value)
        {
            scaleFactor = value;
        }

        public void SwitchLockedState()
        {
            ReleaseInterceptedControllerInputs();
            bool wasLocked = _locked;
            _locked = !_locked;
        }

        public bool IsEnabled()
        {
            return !_locked; // Returns true if not locked (enabled)
        }

        public void SwitchStreamProofState()
        {
            _isStreamProof = !_isStreamProof;
        }

        byte[] wUpByteArray = new byte[] { 17, 0, 1, 0, 0, 0, 0, 0, };
        byte[] sUpByteArray = new byte[] { 31, 0, 1, 0, 0, 0, 0, 0, };
        byte[] aUpByteArray = new byte[] { 30, 0, 1, 0, 0, 0, 0, 0, };
        byte[] dUpByteArray = new byte[] { 32, 0, 1, 0, 0, 0, 0, 0, };

        public void ReleaseInterceptedControllerInputs()
        {
            // Reset movement key states
            _keyLeft = false;
            _keyRight = false;
            _keyUp = false;
            _keyDown = false;
            // Reset action key states
            // Reset mouse states
            _leftMouseDown = false;
            _rightMouseDown = false;
            // Reset controller button states
            _keyRSB = false;
            _keyLSB = false;
            _keyRB = false;
            _keyRT = false;
            _keyLB = false;
            _keyLT = false;
            _keyY = false;
            _keyA = false;
            _keyX = false;
            _keyB = false;
            // Reset D-pad states
            _keyDPadUp = false;
            _keyDPadDown = false;
            _keyDPadLeft = false;
            _keyDPadRight = false;
            // Reset menu button states
            _keyBack = false;
            _keyStart = false;
            // Reset controller face buttons
            _controller.SetButtonState(Xbox360Button.A, false);
            _controller.SetButtonState(Xbox360Button.B, false);
            _controller.SetButtonState(Xbox360Button.X, false);
            _controller.SetButtonState(Xbox360Button.Y, false);
            // Reset controller shoulder buttons
            _controller.SetButtonState(Xbox360Button.LeftShoulder, false);
            _controller.SetButtonState(Xbox360Button.RightShoulder, false);
            // Reset controller thumb buttons
            _controller.SetButtonState(Xbox360Button.LeftThumb, false);
            _controller.SetButtonState(Xbox360Button.RightThumb, false);
            // Reset menu buttons
            _controller.SetButtonState(Xbox360Button.Back, false);
            _controller.SetButtonState(Xbox360Button.Start, false);
            // Reset D-pad
            _controller.SetButtonState(Xbox360Button.Up, false);
            _controller.SetButtonState(Xbox360Button.Down, false);
            _controller.SetButtonState(Xbox360Button.Left, false);
            _controller.SetButtonState(Xbox360Button.Right, false);
            // Reset triggers
            _controller.SetSliderValue(Xbox360Slider.LeftTrigger, 0);
            _controller.SetSliderValue(Xbox360Slider.RightTrigger, 0);
            // Reset analog sticks
            _controller.SetAxisValue(Xbox360Axis.LeftThumbX, 0);
            _controller.SetAxisValue(Xbox360Axis.LeftThumbY, 0);
            _controller.SetAxisValue(Xbox360Axis.RightThumbX, 0);
            _controller.SetAxisValue(Xbox360Axis.RightThumbY, 0);

            // --- Enhanced Left Stick Movement: Reset new state variables ---
            _leftStickTargetX = 0.0;
            _leftStickTargetY = 0.0;
            _leftStickCurrentX = 0.0;
            _leftStickCurrentY = 0.0;
            _leftStickNeedsUpdate = true; // Trigger an update to send 0,0 to controller
            // Ensure the controller stick resets immediately
            // (Already done by setting axes to 0 above, but good to be explicit)
            _lastLeftStickUpdateTime = DateTime.Now; // Reset time reference
            // --- End Enhanced Left Stick Movement ---

            // Send key release events to the system
            interception_send(_interceptionContext, _keyboardDevice, wUpByteArray, 1);
            interception_send(_interceptionContext, _keyboardDevice, sUpByteArray, 1);
            interception_send(_interceptionContext, _keyboardDevice, aUpByteArray, 1);
            interception_send(_interceptionContext, _keyboardDevice, dUpByteArray, 1);
            // Reset direction states
            _lastDirectionX = DirectionStateX.None;
            _lastDirectionY = DirectionStateY.None;
        }

        public void ConnectController()
        {
            _controller.Connect();
        }

        public void DisconnectController()
        {
            _controller.Disconnect();
        }

        private bool _isStreamProof = false;

        public void SaveConfiguration(string filePath)
        {
            StringBuilder configData = new StringBuilder();
            var scanCodeProperties = typeof(ScanCodes).GetProperties(BindingFlags.Public | BindingFlags.Static);
            foreach (var property in scanCodeProperties)
            {
                var value = property.GetValue(null);
                configData.AppendLine($"{property.Name}={value}");
            }
            // bools
            configData.AppendLine($"_southpaw={_southpaw}");
            configData.AppendLine($"_streamProof={_isStreamProof}");
            //sens
            configData.AppendLine($"sensX={sensX}");
            configData.AppendLine($"sensY={sensY}");
            configData.AppendLine($"scaleFactor={scaleFactor}");
            configData.AppendLine($"expFactor={expFactor}");
            // Mouse button bindings
            configData.AppendLine($"LeftMouseBinding={_leftMouseBinding}");
            configData.AppendLine($"RightMouseBinding={_rightMouseBinding}");
            configData.AppendLine($"MiddleMouseBinding={_middleMouseBinding}");
            // Anti-Recoil settings
            configData.AppendLine($"AntiRecoilEnabled={AntiRecoilEnabled}");
            configData.AppendLine($"VerticalRecoilStrength={VerticalRecoilStrength}");
            //toggle
            configData.AppendLine($"TOGGLE={ScanCodes.TOGGLE}");
            File.WriteAllText(filePath, configData.ToString());
        }

        public void LoadConfiguration(string filePath)
        {
            try
            {
                var configData = ConfigUtil.ReadConfigFile(filePath);
                if (configData != null)
                {
                    // Load mouse button bindings
                    _leftMouseBinding = configData.LeftMouseBinding;
                    _rightMouseBinding = configData.RightMouseBinding;
                    _middleMouseBinding = configData.MiddleMouseBinding;
                    // Load other settings
                    if (configData.BooleanSettings.TryGetValue("_southpaw", out bool southpaw))
                    {
                        _southpaw = southpaw;
                    }
                    if (configData.BooleanSettings.TryGetValue("_streamProof", out bool streamProof))
                    {
                        _isStreamProof = streamProof;
                    }
                    // Load sensitivity settings
                    if (configData.SensitiviySettings.TryGetValue("sensX", out double sensXValue))
                    {
                        sensX = sensXValue;
                    }
                    if (configData.SensitiviySettings.TryGetValue("sensY", out double sensYValue))
                    {
                        sensY = sensYValue;
                    }
                    if (configData.SensitiviySettings.TryGetValue("scaleFactor", out double scaleFactorValue))
                    {
                        scaleFactor = scaleFactorValue;
                    }
                    if (configData.SensitiviySettings.TryGetValue("expFactor", out double expFactorValue))
                    {
                        expFactor = expFactorValue;
                    }
                    // Load anti-recoil settings
                    if (configData.BooleanSettings.TryGetValue("AntiRecoilEnabled", out bool antiRecoilEnabled))
                    {
                        AntiRecoilEnabled = antiRecoilEnabled;
                    }
                    if (configData.SensitiviySettings.TryGetValue("VerticalRecoilStrength", out double verticalRecoilStrength))
                    {
                        VerticalRecoilStrength = (int)verticalRecoilStrength;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error loading configuration: {ex.Message}", "Error",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        public void SetToggleMode(bool isToggleMode)
        {
            _isContextBindedToMouse = isToggleMode;
            _isContextBindedToMouse = isToggleMode;
        }

        public void SetLeftMouseBinding(Action action)
        {
            _leftMouseBinding = action;
        }

        public void SetRightMouseBinding(Action action)
        {
            _rightMouseBinding = action;
        }

        public void SetMiddleMouseBinding(Action action)
        {
            _middleMouseBinding = action;
        }

        public void UpdateMapping(Action action, int scanCode)
        {
            switch (action)
            {
                case Action.A:
                    ScanCodes.ABUTTON = scanCode;
                    break;
                case Action.B:
                    ScanCodes.BBUTTON = scanCode;
                    break;
                case Action.X:
                    ScanCodes.XBUTTON = scanCode;
                    break;
                case Action.Y:
                    ScanCodes.YBUTTON = scanCode;
                    break;
                case Action.LB:
                    ScanCodes.LB = scanCode;
                    break;
                case Action.RB:
                    ScanCodes.RB = scanCode;
                    break;
                case Action.LSB:
                    ScanCodes.LSB = scanCode;
                    break;
                case Action.RSB:
                    ScanCodes.RSB = scanCode;
                    break;
                case Action.DPadUp:
                    ScanCodes.DPAD_UP = scanCode;
                    break;
                case Action.DPadDown:
                    ScanCodes.DPAD_DOWN = scanCode;
                    break;
                case Action.DPadLeft:
                    ScanCodes.DPAD_LEFT = scanCode;
                    break;
                case Action.DPadRight:
                    ScanCodes.DPAD_RIGHT = scanCode;
                    break;
                case Action.Back:
                    ScanCodes.BACK = scanCode;
                    break;
                case Action.Start:
                    ScanCodes.START = scanCode;
                    break;
                case Action.LT:
                    ScanCodes.LT = scanCode;
                    break;
                case Action.RT:
                    ScanCodes.RT = scanCode;
                    break;
            }
        }

        private void HandleMouseAction(Action action, bool isPressed)
        {
            switch (action)
            {
                case Action.A:
                    _controller.SetButtonState(Xbox360Button.A, isPressed);
                    break;
                case Action.B:
                    _controller.SetButtonState(Xbox360Button.B, isPressed);
                    break;
                case Action.X:
                    _controller.SetButtonState(Xbox360Button.X, isPressed);
                    break;
                case Action.Y:
                    _controller.SetButtonState(Xbox360Button.Y, isPressed);
                    break;
                case Action.LB:
                    _controller.SetButtonState(Xbox360Button.LeftShoulder, isPressed);
                    break;
                case Action.RB:
                    _controller.SetButtonState(Xbox360Button.RightShoulder, isPressed);
                    break;
                case Action.LT:
                    _controller.SetSliderValue(Xbox360Slider.LeftTrigger, isPressed ? byte.MaxValue : byte.MinValue);
                    break;
                case Action.RT:
                    _controller.SetSliderValue(Xbox360Slider.RightTrigger, isPressed ? byte.MaxValue : byte.MinValue);
                    if (AntiRecoilEnabled)
                    {
                        _isFiring = isPressed;
                    }
                    break;
                case Action.DPadUp:
                case Action.MouseMiddle:
                    _controller.SetButtonState(Xbox360Button.Up, isPressed);
                    break;
                case Action.DPadDown:
                    _controller.SetButtonState(Xbox360Button.Down, isPressed);
                    break;
                case Action.DPadLeft:
                    _controller.SetButtonState(Xbox360Button.Left, isPressed);
                    break;
                case Action.DPadRight:
                    _controller.SetButtonState(Xbox360Button.Right, isPressed);
                    break;
            }
        }

        public static class MathHelper
        {
            public static double Clamp(double value, double min, double max)
            {
                return (value < min) ? min : (value > max) ? max : value;
            }
            public static int Clamp(int value, int min, int max)
            {
                return (value < min) ? min : (value > max) ? max : value;
            }
        }

        // Helper methods for Logitech mouse detection and handling
        private bool IsLogitechMouse(int deviceId)
        {
            // This is a simple check based on common Logitech device IDs
            // A more comprehensive check would query the device properties
            return (deviceId >= 10 && deviceId <= 20); // Common range for Logitech devices
        }

        private bool ShouldPassThroughLogitechEvent(MouseStroke stroke)
        {
            // Logitech mice often need special handling for certain events
            // For example, their additional buttons or specific movement patterns
            // Pass through special buttons (e.g., forward/back, DPI buttons)
            if ((stroke.state & 0xFF00) != 0)
            {
                return true;
            }
            // Pass through specific movement patterns that might be gestures
            if (stroke.x > 100 || stroke.y > 100)
            {
                return true;
            }
            return false;
        }
    }
}