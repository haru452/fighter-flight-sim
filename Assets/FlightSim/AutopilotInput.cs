using UnityEngine;
using UnityEngine.InputSystem;

namespace FlightSim
{
    /// <summary>
    /// Reads the "Autopilot" map of FlightControls.inputactions (AutopilotTest scene). The step axes report -1, 0 or +1
    /// only on the frame a key is pressed: left/right heading, down/up altitude, Ctrl/Shift speed.
    /// </summary>
    public class AutopilotInput : MonoBehaviour
    {
        [SerializeField] private InputActionAsset actions;

        private InputActionMap _map;
        private InputAction _heading, _altitude, _speed, _record, _camera, _reset;

        public int HeadingStep { get { return Step(_heading); } }
        public int AltitudeStep { get { return Step(_altitude); } }
        public int SpeedStep { get { return Step(_speed); } }
        public bool RecordTogglePressed { get { return _record != null && _record.WasPressedThisFrame(); } }
        public bool CameraSwitchPressed { get { return _camera != null && _camera.WasPressedThisFrame(); } }
        public bool ResetPressed { get { return _reset != null && _reset.WasPressedThisFrame(); } }

        private void OnEnable()
        {
            if (actions == null)
            {
                Debug.LogError("AutopilotInput: no InputActionAsset assigned (expected FlightControls.inputactions)");
                return;
            }
            _map = actions.FindActionMap("Autopilot", true);
            _heading = _map.FindAction("HeadingStep", true);
            _altitude = _map.FindAction("AltitudeStep", true);
            _speed = _map.FindAction("SpeedStep", true);
            _record = _map.FindAction("ToggleRecord", true);
            _camera = _map.FindAction("SwitchCamera", true);
            _reset = _map.FindAction("ResetFlight", true);
            _map.Enable();
        }

        private void OnDisable()
        {
            if (_map != null) _map.Disable();
        }

        private static int Step(InputAction a)
        {
            if (a == null || !a.WasPressedThisFrame()) return 0;
            float v = a.ReadValue<float>();
            return v > 0.5f ? 1 : (v < -0.5f ? -1 : 0);
        }
    }
}
