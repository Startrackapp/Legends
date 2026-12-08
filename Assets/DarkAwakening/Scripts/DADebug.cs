using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DarkAwakening
{
    /// <summary>
    /// Editor-only diagnostic panel (never in a player build): number keys switch groups of effects off/on so a rendering
    /// artefact can be traced to its source. Backquote (the key under Esc) hides or shows the panel.
    /// </summary>
    public class DADebug : MonoBehaviour
    {
#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<DADebug>() != null) return;
            new GameObject("DADebug").AddComponent<DADebug>();
        }

        class Group
        {
            public string label;
            public Key key;
            public bool off;
            public bool experiment;     // shows 'TEST' instead of 'OFF'
        }

        readonly Group[] groups =
        {
            new Group { label = "Point/spot lights", key = Key.Digit1 },
            new Group { label = "Directional lights (moon)", key = Key.Digit2 },
            new Group { label = "Fog", key = Key.Digit3 },
            new Group { label = "Sky reflections", key = Key.Digit4 },
            new Group { label = "Skybox", key = Key.Digit5 },
            new Group { label = "Outdoors", key = Key.Digit6 },
            new Group { label = "Mist + fireflies", key = Key.Digit7 },
            new Group { label = "Head overlays (fade/vignette)", key = Key.Digit8 },
            new Group { label = "House shell", key = Key.Digit9 },
            new Group { label = "Texts + Krasue", key = Key.Digit0 },
            new Group { label = "Volumes (post-processing)", key = Key.P },
            new Group { label = "TEST fog: Exponential", key = Key.F, experiment = true },
            new Group { label = "TEST fog: Linear 3-60 m", key = Key.G, experiment = true },
            new Group { label = "TEST camera far plane 80 m", key = Key.H, experiment = true },
            new Group { label = "TEST HDR off (camera)", key = Key.J, experiment = true },
            new Group { label = "TEST render scale 1.0 + no upscaling", key = Key.K, experiment = true },
            new Group { label = "TEST MSAA off", key = Key.L, experiment = true },
            new Group { label = "TEST point lights per-PIXEL (now: per-vertex)", key = Key.N, experiment = true },
        };
        float savedFar = 400f;
        bool savedHdr = true;

        bool show = true;
        float savedReflect;
        Material savedSky;
        readonly Dictionary<Object, bool> saved = new Dictionary<Object, bool>();
        readonly Dictionary<string, GameObject> byName = new Dictionary<string, GameObject>();
        GUIStyle richStyle;

        void Start()
        {
            savedReflect = RenderSettings.reflectionIntensity;
            savedSky = RenderSettings.skybox;
            if (Camera.main != null) { savedFar = Camera.main.farClipPlane; savedHdr = Camera.main.allowHDR; }
            foreach (string n in new[] { "Outdoors", "Mist", "Fireflies", "House", "Krasue" })
            {
                GameObject go = GameObject.Find(n);
                if (go != null) byName[n] = go;
            }
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.backquoteKey.wasPressedThisFrame) show = !show;
            for (int i = 0; i < groups.Length; i++)
            {
                if (!kb[groups[i].key].wasPressedThisFrame) continue;
                groups[i].off = !groups[i].off;
                Debug.Log("[DADebug] " + groups[i].label + " -> " + (groups[i].off ? "OFF" : "ON"));
                if (i == 0 || i == 1) ApplyLights(i == 1, groups[i].off);
                if (i == 7) ApplyRenderers(HeadOverlays(), groups[i].off);
                if (i == 9) ApplyRenderers(TextRenderers(), groups[i].off);
                if (i == 10) ApplyBehaviours("Volume", groups[i].off);
                if (i >= 15 && i <= 17) ApplyPipeline();
            }
        }

        void LateUpdate()
        {
            // re-applied every frame because the game scripts switch some of these on and off themselves
            if (groups[0].off) ApplyLights(false, true);
            if (groups[1].off) ApplyLights(true, true);
            if (groups[7].off) ApplyRenderers(HeadOverlays(), true);
            if (groups[9].off) ApplyRenderers(TextRenderers(), true);
            RenderSettings.fog = !groups[2].off;
            if (groups[11].off) RenderSettings.fogMode = FogMode.Exponential;
            if (groups[12].off) { RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogStartDistance = 3f; RenderSettings.fogEndDistance = 60f; }
            if (!groups[11].off && !groups[12].off) RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.reflectionIntensity = groups[3].off ? 0f : savedReflect;
            RenderSettings.skybox = groups[4].off ? null : savedSky;
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = groups[13].off ? 80f : savedFar;
                cam.allowHDR = groups[14].off ? false : savedHdr;
                if (groups[4].off) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; }
                else if (cam.clearFlags == CameraClearFlags.SolidColor) cam.clearFlags = CameraClearFlags.Skybox;
            }
            SetActive("Outdoors", !groups[5].off);
            SetActive("Mist", !groups[6].off);
            SetActive("Fireflies", !groups[6].off);
            SetActive("House", !groups[8].off);
            SetActive("Krasue", !groups[9].off);
        }

        readonly Dictionary<string, object> pipeSavedFields = new Dictionary<string, object>();
        bool pipeTouched;

        // sets private fields of the URP asset for the test and puts the original values back when the test is switched off
        void SetPipeField(string field, bool test, object testValue)
        {
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            if (rp == null) return;
            var f = rp.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (f == null) { Debug.Log("[DADebug] URP field not found: " + field); return; }
            if (!pipeSavedFields.ContainsKey(field)) { pipeSavedFields[field] = f.GetValue(rp); Debug.Log("[DADebug] URP " + field + " = " + pipeSavedFields[field]); }
            f.SetValue(rp, test ? testValue : pipeSavedFields[field]);
            pipeTouched = true;
        }

        void ApplyPipeline()
        {
            SetPipeField("m_RenderScale", groups[15].off, 1f);
            SetPipeField("m_UpscalingFilter", groups[15].off, System.Enum.ToObject(System.Type.GetType("UnityEngine.Rendering.Universal.UpscalingFilterSelection, Unity.RenderPipelines.Universal.Runtime") ?? typeof(int), 0));
            SetPipeField("m_MSAA", groups[16].off, 1);
            SetPipeField("m_AdditionalLightsRenderingMode", groups[17].off, System.Enum.ToObject(System.Type.GetType("UnityEngine.Rendering.Universal.LightRenderingMode, Unity.RenderPipelines.Universal.Runtime") ?? typeof(int), 2));
        }

        void OnDestroy() { if (pipeTouched) { for (int i = 15; i <= 17; i++) groups[i].off = false; ApplyPipeline(); } }       // never leave the render pipeline asset modified

        void SetActive(string n, bool on)
        {
            if (byName.TryGetValue(n, out GameObject go) && go != null && go.activeSelf != on) go.SetActive(on);
        }

        void ApplyLights(bool directional, bool off)
        {
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if ((l.type == LightType.Directional) != directional) continue;
                if (off) { if (!saved.ContainsKey(l)) saved[l] = l.enabled; l.enabled = false; }
                else if (saved.TryGetValue(l, out bool was)) { l.enabled = was; saved.Remove(l); }
            }
        }

        void ApplyRenderers(List<Renderer> list, bool off)
        {
            foreach (Renderer r in list)
            {
                if (r == null) continue;
                if (off) { if (!saved.ContainsKey(r)) saved[r] = r.enabled; r.enabled = false; }
                else if (saved.TryGetValue(r, out bool was)) { r.enabled = was; saved.Remove(r); }
            }
        }

        void ApplyBehaviours(string typeName, bool off)
        {
            foreach (Behaviour b in FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
            {
                if (b.GetType().Name != typeName) continue;
                if (off) { if (!saved.ContainsKey(b)) saved[b] = b.enabled; b.enabled = false; }
                else if (saved.TryGetValue(b, out bool was)) { b.enabled = was; saved.Remove(b); }
            }
        }

        static List<Renderer> HeadOverlays()
        {
            var list = new List<Renderer>();
            Camera cam = Camera.main;
            if (cam == null) return list;
            foreach (Renderer r in cam.GetComponentsInChildren<Renderer>(true))
                if (r.name == "Fade" || r.name == "Vignette" || r.name == "Grain") list.Add(r);
            return list;
        }

        static List<Renderer> TextRenderers()
        {
            var list = new List<Renderer>();
            foreach (TMPro.TextMeshPro t in FindObjectsByType<TMPro.TextMeshPro>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Renderer r = t.GetComponent<Renderer>();
                if (r != null) list.Add(r);
            }
            return list;
        }

        void OnGUI()
        {
            if (!show) return;
            if (richStyle == null) richStyle = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 13 };
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(6, 6, 330, 30 + groups.Length * 20), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(12, 8, 290, 20), "DEBUG   ( ` = hide )", richStyle);
            for (int i = 0; i < groups.Length; i++)
            {
                string k = groups[i].key.ToString().Replace("Digit", "");
                GUI.Label(new Rect(12, 30 + i * 20, 320, 20), "[" + k + "] " + groups[i].label + " : " + (groups[i].off ? "<color=#ff6060><b>" + (groups[i].experiment ? "TEST" : "OFF") + "</b></color>" : (groups[i].experiment ? "-" : "on")), richStyle);
            }
        }
#endif
    }
}
