using System.Collections.Generic;
using FlightCore.Combat;
using FlightCore.Dynamics;
using FlightCore.Math;
using UnityEngine;

namespace FlightSim
{
    /// <summary>
    /// Shows the weapons range of the manual scene: places the target aircraft, draws tracers (every round marked
    /// as a tracer, as a short streak), missiles (a small body with a smoke trail) and the target's flares (a glowing
    /// head with a short smoke tail), and adds a HUD: a box on the
    /// target with its range and closing speed, LOCK, one line per missile and TARGET DESTROYED. Display only; the
    /// range itself (WeaponsRange) steps with the flight core.
    /// </summary>
    public class WeaponsRangeView : MonoBehaviour
    {
        [SerializeField] private FlightSimRunner runner;
        [SerializeField] private Transform target;
        [SerializeField] private int fontSize = 16;

        private const float TracerSeconds = 0.03f; // streak length = this much of the round's travel
        private const float TracerWidth = 0.4f;
        private const float MissileLength = 3.0f;
        private const float MissileDiameter = 0.13f;
        private const double FlareWidth = 2.0;

        private readonly List<LineRenderer> _tracers = new List<LineRenderer>();
        private readonly List<MissileVisual> _missiles = new List<MissileVisual>();
        private readonly List<LineRenderer> _flares = new List<LineRenderer>();
        private Material _lineMaterial;
        private GUIStyle _style, _big;
        private Texture2D _white;

        private sealed class MissileVisual
        {
            public GameObject Root;   // moved with the missile; carries the trail
            public MeshRenderer Mesh; // the body, hidden when the missile ends
            public TrailRenderer Trail;
        }

        private WeaponsRange Range { get { return runner != null ? runner.Range : null; } }

        private void LateUpdate()
        {
            WeaponsRange r = Range;
            if (r == null)
            {
                if (target != null) target.gameObject.SetActive(false);
                return;
            }
            if (_lineMaterial == null) _lineMaterial = new Material(Shader.Find("Sprites/Default"));

            if (target != null)
            {
                target.gameObject.SetActive(r.TargetAlive);
                AircraftState t = r.Target.Sim.State;
                target.SetPositionAndRotation(CoordinateBridge.NedToUnity(t.PositionNed),
                                              CoordinateBridge.AttitudeToUnity(t.Attitude));
            }
            DrawTracers(r);
            DrawMissiles(r);
            DrawFlares(r);
        }

        private void DrawTracers(WeaponsRange r)
        {
            int used = 0;
            foreach (Bullet b in r.Gun.Bullets)
            {
                if (!b.Tracer) continue;
                if (used == _tracers.Count) _tracers.Add(NewTracer());
                LineRenderer line = _tracers[used++];
                line.enabled = true;
                line.SetPosition(0, CoordinateBridge.NedToUnity(b.PositionNed));
                line.SetPosition(1, CoordinateBridge.NedToUnity(b.PositionNed - b.VelocityNed * TracerSeconds));
            }
            for (int i = used; i < _tracers.Count; i++) _tracers[i].enabled = false;
        }

        private LineRenderer NewTracer()
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = TracerWidth;
            line.endWidth = TracerWidth * 0.5f;
            line.startColor = new Color(1f, 0.95f, 0.5f);
            line.endColor = new Color(1f, 0.5f, 0.1f, 0.6f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        // Each flare: a glowing head with a fading smoke tail behind it (0.3 s of its travel, at least 3 m), its
        // width following the flare's brightness. Pooled line renderers (a pooled trail would streak when reused).
        private void DrawFlares(WeaponsRange r)
        {
            IrConfig ir = r.MissileSettings.Ir;
            int used = 0;
            foreach (FlightCore.Combat.Flare f in r.TargetFlares.Flares)
            {
                double glow = System.Math.Min(1.0, Infrared.FlareIntensity(ir, f) / ir.FlarePeak);
                if (used == _flares.Count) _flares.Add(NewFlare());
                LineRenderer line = _flares[used++];
                line.enabled = true;
                Vec3 back = f.VelocityNed * 0.3;
                if (back.Length < 3.0) back = back.Length > 1e-6 ? back * (3.0 / back.Length) : new Vec3(0, 0, -3);
                line.SetPosition(0, CoordinateBridge.NedToUnity(f.PositionNed));
                line.SetPosition(1, CoordinateBridge.NedToUnity(f.PositionNed - back));
                float w = (float)(FlareWidth * (0.3 + 0.7 * glow));
                line.startWidth = w;
                line.endWidth = w * 2.5f;
                line.startColor = new Color(1f, 0.95f, 0.8f, (float)(0.4 + 0.6 * glow));
                line.endColor = new Color(0.85f, 0.85f, 0.85f, 0f);
            }
            for (int i = used; i < _flares.Count; i++) _flares[i].enabled = false;
        }

        private LineRenderer NewFlare()
        {
            var go = new GameObject("Flare");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        private void DrawMissiles(WeaponsRange r)
        {
            IReadOnlyList<Missile> ms = r.Missiles;
            // Reset clears the list: drop the visuals of missiles that are gone.
            while (_missiles.Count > ms.Count)
            {
                MissileVisual v = _missiles[_missiles.Count - 1];
                Destroy(v.Root);
                _missiles.RemoveAt(_missiles.Count - 1);
            }
            for (int i = 0; i < ms.Count; i++)
            {
                Missile m = ms[i];
                if (i == _missiles.Count) _missiles.Add(NewMissile(m));
                MissileVisual v = _missiles[i];
                if (m.Status != MissileStatus.Flying)
                {
                    v.Trail.emitting = false;
                    v.Mesh.enabled = false;
                    continue;
                }
                Vector3 vel = CoordinateBridge.NedToUnity(m.State.VelocityNed) - CoordinateBridge.NedToUnity(new Vec3());
                Quaternion rot = vel.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(vel) : Quaternion.identity;
                v.Root.transform.SetPositionAndRotation(CoordinateBridge.NedToUnity(m.State.PositionNed), rot);
            }
        }

        private MissileVisual NewMissile(Missile m)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Missile";
            Destroy(body.GetComponent<Collider>());
            // Cylinder is 2 m tall along y: turn it to lie along z (the look direction), scale to the missile size.
            GameObject root = new GameObject("MissileRoot");
            root.transform.SetParent(transform, false);
            body.transform.SetParent(root.transform, false);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(MissileDiameter * 3f, MissileLength * 0.5f, MissileDiameter * 3f);
            body.GetComponent<MeshRenderer>().sharedMaterial = _lineMaterial;
            root.transform.position = CoordinateBridge.NedToUnity(m.State.PositionNed);

            var trail = root.AddComponent<TrailRenderer>();
            trail.sharedMaterial = _lineMaterial;
            trail.time = 4f;
            trail.minVertexDistance = 5f;
            trail.startWidth = 1.2f;
            trail.endWidth = 4f;
            trail.startColor = new Color(0.95f, 0.95f, 0.95f, 0.8f);
            trail.endColor = new Color(0.8f, 0.8f, 0.8f, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new MissileVisual { Root = root, Mesh = body.GetComponent<MeshRenderer>(), Trail = trail };
        }

        private void OnGUI()
        {
            WeaponsRange r = Range;
            if (r == null || runner.Session == null) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, richText = true };
                _big = new GUIStyle(GUI.skin.label)
                {
                    fontSize = fontSize * 2, richText = true, alignment = TextAnchor.MiddleCenter
                };
                _white = Texture2D.whiteTexture;
            }

            AircraftState p = runner.Session.Sim.State;
            if (r.TargetAlive) DrawTargetBox(r, p);
            else
                GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 60),
                          "<color=red>TARGET DESTROYED</color>", _big);

            var lines = new System.Text.StringBuilder();
            for (int i = 0; i < r.Missiles.Count; i++)
                lines.Append("MSL ").Append(i + 1).Append("  ").Append(MissileLine(r.Missiles[i], r)).Append('\n');
            if (lines.Length > 0)
                GUI.Label(new Rect(Screen.width - 420, 10, 410, 24 * 3), lines.ToString(), _style);
        }

        private void DrawTargetBox(WeaponsRange r, in AircraftState p)
        {
            Camera cam = ActiveCamera();
            if (cam == null) return;
            AircraftState t = r.Target.Sim.State;
            Vector3 sp = cam.WorldToScreenPoint(CoordinateBridge.NedToUnity(t.PositionNed));
            if (sp.z <= 0f) return; // behind the camera
            float x = sp.x, y = Screen.height - sp.y;
            const float half = 22f;
            Color c = r.Locked ? Color.red : Color.green;
            Frame(new Rect(x - half, y - half, 2 * half, 2 * half), c, 2f);

            Vec3 rel = t.PositionNed - p.PositionNed;
            Vec3 relVel = t.Attitude.RotateBodyToEarth(t.VelocityBody) - p.Attitude.RotateBodyToEarth(p.VelocityBody);
            double range = rel.Length;
            double closingKt = range > 1e-6 ? -Vec3.Dot(rel, relVel) / range * OverlayText.MpsToKt : 0.0;
            string text = (range >= 1000.0 ? (range / 1000.0).ToString("F2") + " km" : range.ToString("F0") + " m")
                          + "\n" + closingKt.ToString("F0") + " kt";
            if (r.Locked) text = "<color=red>LOCK</color>\n" + text;
            GUI.Label(new Rect(x + half + 4, y - half, 200, 80), text, _style);
        }

        private static string MissileLine(Missile m, WeaponsRange r)
        {
            switch (m.Status)
            {
                case MissileStatus.Hit:
                    return "<color=red>HIT</color>  " + m.ClosestM.ToString("F1") + " m";
                case MissileStatus.Missed:
                    return "MISS " + m.ClosestM.ToString("F1") + " m" + (m.WasDecoyed ? " (decoyed)" : "");
                case MissileStatus.Expired:
                    return "gone" + (m.ClosestM < 1e6 ? "  (closest " + m.ClosestM.ToString("F0") + " m)" : "")
                           + (m.WasDecoyed ? " (decoyed)" : "");
            }
            string speed = m.State.VelocityNed.Length.ToString("F0") + " m/s";
            if (!m.Guided) return speed + "  <color=orange>LOST</color>" + (m.WasDecoyed ? " (decoyed)" : "");
            if (m.Decoyed) return speed + "  <color=yellow>DECOYED</color>";
            double d = (r.Target.Sim.State.PositionNed - m.State.PositionNed).Length;
            return speed + "  to target " + (d >= 1000.0 ? (d / 1000.0).ToString("F2") + " km" : d.ToString("F0") + " m");
        }

        private static Camera ActiveCamera()
        {
            foreach (Camera c in Camera.allCameras) if (c.enabled) return c;
            return null;
        }

        private void Frame(Rect rc, Color c, float w)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(rc.x, rc.y, rc.width, w), _white);
            GUI.DrawTexture(new Rect(rc.x, rc.yMax - w, rc.width, w), _white);
            GUI.DrawTexture(new Rect(rc.x, rc.y, w, rc.height), _white);
            GUI.DrawTexture(new Rect(rc.xMax - w, rc.y, w, rc.height), _white);
            GUI.color = old;
        }
    }
}
