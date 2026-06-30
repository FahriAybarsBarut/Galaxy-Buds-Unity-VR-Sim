using UnityEngine;

namespace Archura.BudsVRSimulator
{
    /// <summary>
    /// Small in-game diagnostics overlay for MVP validation.
    /// </summary>
    public class BudsDebugHud : MonoBehaviour
    {
        public BudsHeadtrackingReceiver receiver;
        public BudsHeadtrackingApplier applier;
        public bool visible = true;
        public KeyCode toggleKey = KeyCode.F1;
        public Rect panelRect = new Rect(12.0f, 12.0f, 360.0f, 214.0f);
        public bool showOnlyInPlayMode = true;

        private GUIStyle labelStyle;
        private GUIStyle titleStyle;

        private void Awake()
        {
            ResolveReferences();
        }

        private void Update()
        {
            if (Input.GetKeyDown(toggleKey))
            {
                visible = !visible;
            }

            ResolveReferences();
        }

        private void OnGUI()
        {
            if (!visible || (showOnlyInPlayMode && !Application.isPlaying))
            {
                return;
            }

            EnsureStyles();
            BudsConnectionStatus status = receiver != null ? receiver.Status : new BudsConnectionStatus();
            BudsHeadtrackingData data = receiver != null ? receiver.LastData : default;

            GUILayout.BeginArea(panelRect, GUI.skin.box);
            GUILayout.Label("BudsVR Simulator", titleStyle);
            DrawLine("Tracking", status.state + " - " + status.message);
            DrawLine("Port", receiver != null ? receiver.port.ToString() : "No receiver");
            DrawLine("Packet rate", status.packetRateHz.ToString("0.0") + " Hz");
            DrawLine("Latency", status.latencyMs.ToString("0.0") + " ms");
            DrawLine("Last packet age", status.lastPacketAgeSeconds.ToString("0.000") + " s");
            DrawLine("Sequence", status.lastSequence.ToString());
            DrawLine("Lost estimate", status.estimatedLostPackets.ToString());
            DrawLine("Raw Euler", FormatVector(data.eulerDegrees));

            if (applier != null)
            {
                DrawLine("Processed Euler", FormatVector(applier.LastProcessedEuler));
                DrawLine("Target", applier.HasTarget ? applier.target.name : "Missing");
            }
            else
            {
                DrawLine("Applier", "Missing");
            }

            GUILayout.EndArea();
        }

        private void ResolveReferences()
        {
            if (receiver == null)
            {
                receiver = FindObjectOfType<BudsHeadtrackingReceiver>();
            }

            if (applier == null)
            {
                applier = FindObjectOfType<BudsHeadtrackingApplier>();
            }
        }

        private void EnsureStyles()
        {
            if (labelStyle != null)
            {
                return;
            }

            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                normal = { textColor = Color.white }
            };
            titleStyle = new GUIStyle(labelStyle)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 14
            };
        }

        private void DrawLine(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, labelStyle, GUILayout.Width(120.0f));
            GUILayout.Label(value, labelStyle);
            GUILayout.EndHorizontal();
        }

        private static string FormatVector(Vector3 value)
        {
            return string.Format("{0:0.0}, {1:0.0}, {2:0.0}", value.x, value.y, value.z);
        }
    }
}
