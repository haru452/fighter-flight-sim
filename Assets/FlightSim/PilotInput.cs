using UnityEngine;
using UnityEngine.InputSystem;

namespace FlightSim
{
    /// <summary>
    /// Reads the "Flight" map of FlightControls.inputactions. Axes are -1..1: Pitch + = nose up (pull),
    /// Roll + = right, Yaw + = nose right, Throttle + = more power (a rate, integrated by FlightSimRunner).
    /// Buttons report true only on the frame they are pressed (the gun trigger: while held).
    /// </summary>
    public class PilotInput : MonoBehaviour
    {
        [SerializeField] private InputActionAsset actions;

        private InputActionMap _map;
        private InputAction _pitch, _roll, _yaw, _throttle, _record, _camera, _reset, _pitchTrim, _sas;
        private InputAction _fireGun, _fireMissile, _targetManeuver, _dropFlares;

        public float Pitch { get { return Read(_pitch); } }
        public float Roll { get { return Read(_roll); } }
        public float Yaw { get { return Read(_yaw); } }
        public float ThrottleRate { get { return Read(_throttle); } }
        /// <summary>Pitch trim rate input, + = trim nose up ([ key / d-pad down).</summary>
        public float PitchTrim { get { return Read(_pitchTrim); } }
        public bool RecordTogglePressed { get { return Pressed(_record); } }
        public bool CameraSwitchPressed { get { return Pressed(_camera); } }
        public bool ResetPressed { get { return Pressed(_reset); } }
        /// <summary>Stability augmentation on/off (F key).</summary>
        public bool SasTogglePressed { get { return Pressed(_sas); } }
        /// <summary>Gun trigger (Space), true while held.</summary>
        public bool FireGunHeld { get { return _fireGun != null && _fireGun.IsPressed(); } }
        /// <summary>Fire one missile (M).</summary>
        public bool FireMissilePressed { get { return Pressed(_fireMissile); } }
        /// <summary>Weapons range target: break turn / straight (T).</summary>
        public bool TargetManeuverPressed { get { return Pressed(_targetManeuver); } }
        /// <summary>Weapons range target flares (G): true while held; a press drops two pairs.</summary>
        public bool DropFlaresHeld { get { return _dropFlares != null && _dropFlares.IsPressed(); } }

        private void OnEnable()
        {
            if (actions == null)
            {
                Debug.LogError("PilotInput: no InputActionAsset assigned (expected FlightControls.inputactions)");
                return;
            }
            _map = actions.FindActionMap("Flight", true);
            _pitch = _map.FindAction("Pitch", true);
            _roll = _map.FindAction("Roll", true);
            _yaw = _map.FindAction("Yaw", true);
            _throttle = _map.FindAction("Throttle", true);
            _record = _map.FindAction("ToggleRecord", true);
            _camera = _map.FindAction("SwitchCamera", true);
            _reset = _map.FindAction("ResetFlight", true);
            _pitchTrim = _map.FindAction("PitchTrim", false);
            _sas = _map.FindAction("ToggleSas", false);
            _fireGun = _map.FindAction("FireGun", false);
            _fireMissile = _map.FindAction("FireMissile", false);
            _targetManeuver = _map.FindAction("TargetManeuver", false);
            _dropFlares = _map.FindAction("DropFlares", false);
            _map.Enable();
        }

        private void OnDisable()
        {
            if (_map != null) _map.Disable();
        }

        private static float Read(InputAction a)
        {
            return a == null ? 0f : Mathf.Clamp(a.ReadValue<float>(), -1f, 1f);
        }

        private static bool Pressed(InputAction a)
        {
            return a != null && a.WasPressedThisFrame();
        }
    }
}
