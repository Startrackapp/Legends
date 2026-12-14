using System;
using System.Collections;
using UnityEngine;

namespace DarkAwakening
{
    /// <summary>World-space UI for VR: lazy-follow subtitles, hint line, big centre text, 2-button choice panel.</summary>
    public class DAUI : MonoBehaviour
    {
        public DARig rig;

        [Header("Subtitles (lazy follow)")]
        public Transform subRoot;
        public TMPro.TextMeshPro subtitle;
        public Renderer subtitleBg;
        public TMPro.TextMeshPro hint;
        public Renderer hintBg;
        public float subDistance = 2.4f;
        public float subDrop = 0.56f;

        [Header("Centre panel (title, end cards, choice)")]
        public Transform centerRoot;
        public TMPro.TextMeshPro center;
        public Renderer centerBg;
        public DAInteractable choiceA;
        public DAInteractable choiceB;
        public TMPro.TextMeshPro choiceAText;
        public TMPro.TextMeshPro choiceBText;
        public TMPro.TextMeshPro choiceQuestion;
        public Transform choiceRoot;

        [Header("Next button (shown under a sentence that waits for the player)")]
        public GameObject nextRoot;
        public DAInteractable nextBtn;
        public TMPro.TextMeshPro nextText;
        bool nextPressed;
        public AudioClip clickClip;                         // set by the game director
        readonly System.Collections.Generic.Dictionary<DAInteractable, float> pressTime = new System.Collections.Generic.Dictionary<DAInteractable, float>();

        float lagYaw;
        float subAlpha, subTarget;
        float hintAlpha, hintTarget;
        // guide text shown on the player's controller (VR) instead of floating in front of the face
        bool hintWanted, hintLeftHand;
        Transform handRoot; TMPro.TextMeshPro handHint; Renderer handBg; Material handBgMat;
        float handAlpha, handTarget;
        public float handScale = 0.34f;
        float centerAlpha, centerTarget;
        Material subBgMat, hintBgMat, centerBgMat;
        Action<int> choiceCallback;
        readonly System.Collections.Generic.Dictionary<Renderer, Color> baseColors = new System.Collections.Generic.Dictionary<Renderer, Color>();
        bool inited;

        public const string FriendColor = "#9FD3B0";
        public const string FriendName = "Mali";

        [Tooltip("Global multiplier for every text size (lower = smaller text)")]
        public float textScale = 0.2f;
        public float centerScale = 0.3f;

        void Awake()
        {
            if (subtitle != null) subtitle.fontSize *= textScale;
            if (hint != null) hint.fontSize *= textScale;
            if (center != null) center.fontSize *= centerScale;
            if (choiceQuestion != null) choiceQuestion.fontSize *= textScale;
            if (choiceAText != null) choiceAText.fontSize *= textScale;
            if (choiceBText != null) choiceBText.fontSize *= textScale;
            if (nextText != null) nextText.fontSize *= textScale;
            if (subtitleBg != null) subBgMat = subtitleBg.material;
            if (hintBg != null) hintBgMat = hintBg.material;
            if (centerBg != null) centerBgMat = centerBg.material;
        }

        void Start()
        {
            if (choiceA != null) choiceA.Activated += OnChoiceA;
            if (choiceB != null) choiceB.Activated += OnChoiceB;
            if (nextBtn != null) nextBtn.Activated += OnNext;
            if (nextRoot != null) nextRoot.SetActive(false);
            if (choiceRoot != null) choiceRoot.gameObject.SetActive(false);
            BuildHandHint();
            ApplyAlphas();
        }

        void BuildHandHint()
        {
            if (hint == null || hintBg == null) return;
            GameObject root = new GameObject("HandHint");
            handRoot = root.transform;
            GameObject t = Instantiate(hint.gameObject, handRoot, false);
            t.name = "HandHintText"; t.transform.localPosition = Vector3.zero; t.transform.localRotation = Quaternion.identity; t.transform.localScale = Vector3.one;
            handHint = t.GetComponent<TMPro.TextMeshPro>();
            handHint.text = ""; handHint.alpha = 0f;
            GameObject b = Instantiate(hintBg.gameObject, handRoot, false);
            b.name = "HandHintBg"; b.transform.localPosition = new Vector3(0f, 0f, 0.01f); b.transform.localRotation = Quaternion.identity;
            handBg = b.GetComponent<Renderer>();
            handBgMat = new Material(hintBg.sharedMaterial);
            handBg.material = handBgMat;
            handBg.enabled = false;
            root.SetActive(false);
        }

        bool OnHand() { return handRoot != null && rig != null && rig.XRActive && rig.ControllersTracked && rig.PointerHand != null; }

        void UpdateHandHint()
        {
            bool tracked = OnHand();
            hintTarget = 0f;                                  // the guide text lives on the hand panel only (real controller, or a virtual one at the lower corner of the view)
            handTarget = hintWanted ? 1f : 0f;
            handAlpha = Mathf.MoveTowards(handAlpha, handTarget, Time.deltaTime * 3f);
            if (handRoot == null) return;
            bool show = handAlpha > 0.01f;
            if (handRoot.gameObject.activeSelf != show) handRoot.gameObject.SetActive(show);
            if (!show) return;
            Vector3 headP = rig.head.position;
            Vector3 p;
            float sc = handScale;
            if (tracked)
            {
                Transform hand = rig.PointerHand;
                if (hintLeftHand && rig.leftHand != null && rig.leftHand.gameObject.activeSelf) hand = rig.leftHand;
                Vector3 toHead = headP - hand.position;
                p = hand.position + Vector3.up * 0.10f + (toHead.sqrMagnitude > 0.0001f ? toHead.normalized * 0.05f : Vector3.zero);
            }
            else
            {
                // no controller (mouse test / hand tracking): a virtual hand held low in the view, on the left or right as the text says
                p = headP + rig.head.forward * 0.45f + rig.head.right * (hintLeftHand ? -0.20f : 0.20f) + rig.head.up * -0.20f;
                sc = handScale * 0.8f;
            }
            handRoot.position = p;
            Vector3 look = p - headP;
            if (look.sqrMagnitude > 0.0001f) handRoot.rotation = Quaternion.LookRotation(look, tracked ? Vector3.up : rig.head.up);
            handRoot.localScale = Vector3.one * sc;
            handHint.alpha = handAlpha;
            if (handBgMat != null) { Color c = handBgMat.color; c.a = 0.62f * handAlpha; handBgMat.color = c; }
            handBg.enabled = true;
        }

        void Pressed(DAInteractable i)
        {
            pressTime[i] = Time.time;
            if (clickClip != null && rig != null && rig.head != null) AudioSource.PlayClipAtPoint(clickClip, rig.head.position, 0.7f);
        }

        void OnNext(DAInteractable i) { Pressed(i); nextPressed = true; }
        void OnChoiceA(DAInteractable i) { Pressed(i); Pick(0); }
        void OnChoiceB(DAInteractable i) { Pressed(i); Pick(1); }

        void Pick(int idx)
        {
            if (choiceCallback == null) return;
            Action<int> cb = choiceCallback;
            choiceCallback = null;
            StartCoroutine(PickRoutine(idx, cb));
        }

        IEnumerator PickRoutine(int idx, Action<int> cb)
        {
            yield return new WaitForSeconds(0.22f);          // let the press animation play
            if (choiceRoot != null) choiceRoot.gameObject.SetActive(false);
            cb(idx);
        }

        void LateUpdate()
        {
            if (rig == null || rig.head == null) return;
            Transform h = rig.head;
            float yaw = h.eulerAngles.y;
            if (!inited) { lagYaw = yaw; inited = true; }
            float d = Mathf.DeltaAngle(lagYaw, yaw);
            if (Mathf.Abs(d) > 18f) lagYaw += d * (1f - Mathf.Exp(-2.6f * Time.deltaTime));

            if (subRoot != null)
            {
                Vector3 fwd = Quaternion.Euler(0f, lagYaw, 0f) * Vector3.forward;
                Vector3 p = h.position + fwd * subDistance;
                p.y = h.position.y - subDrop;
                subRoot.position = Vector3.Lerp(subRoot.position, p, 1f - Mathf.Exp(-9f * Time.deltaTime));
                Vector3 look = subRoot.position - h.position;
                look.y *= 0.3f;
                if (look.sqrMagnitude > 0.0001f) subRoot.rotation = Quaternion.LookRotation(look, Vector3.up);
            }

            subAlpha = Mathf.MoveTowards(subAlpha, subTarget, Time.deltaTime * 4f);
            UpdateHandHint();
            hintAlpha = Mathf.MoveTowards(hintAlpha, hintTarget, Time.deltaTime * 3f);
            centerAlpha = Mathf.MoveTowards(centerAlpha, centerTarget, Time.deltaTime * 1.5f);
            ApplyAlphas();

            // choice button hover feedback
            if (choiceRoot != null && choiceRoot.gameObject.activeSelf)
            {
                Hover(choiceA);
                Hover(choiceB);
            }
            if (nextRoot != null && nextRoot.activeSelf) Hover(nextBtn);
        }

        void Hover(DAInteractable b)
        {
            if (b == null) return;
            bool hov = rig.Hovered == b;
            float target = hov ? 1.08f : 1f;
            b.transform.localScale = Vector3.Lerp(b.transform.localScale, new Vector3(target, target, target), 1f - Mathf.Exp(-12f * Time.deltaTime));
            // press animation: the cap sinks and shrinks slightly for a moment
            Transform cap = b.transform.Find("Cap");
            if (cap != null)
            {
                float pt; float pk = 0f;
                if (pressTime.TryGetValue(b, out pt)) pk = Mathf.Clamp01(1f - (Time.time - pt) / 0.2f);
                cap.localPosition = new Vector3(0.006f * pk, -0.014f * pk, 0f);
                cap.localScale = Vector3.one * (1f - 0.06f * pk);
            }
            Transform fill = b.transform.Find("Cap/Fill");
            if (fill != null)
            {
                Renderer fr = fill.GetComponent<Renderer>();
                if (fr != null)
                {
                    if (!baseColors.ContainsKey(fr)) baseColors[fr] = fr.material.color;
                    Color bc = baseColors[fr];
                    Color hc = new Color(Mathf.Min(1f, bc.r * 1.9f + 0.12f), Mathf.Min(1f, bc.g * 1.9f + 0.12f), Mathf.Min(1f, bc.b * 1.9f + 0.12f), 1f);
                    fr.material.color = Color.Lerp(fr.material.color, hov ? hc : bc, 1f - Mathf.Exp(-14f * Time.deltaTime));
                }
            }
            Transform frame = b.transform.Find("Cap/Frame");
            if (frame != null)
            {
                Renderer rr = frame.GetComponent<Renderer>();
                if (rr != null)
                {
                    if (!baseColors.ContainsKey(rr)) baseColors[rr] = rr.material.color;
                    Color fc = baseColors[rr];
                    Color fh = Color.Lerp(fc, Color.white, 0.55f);
                    rr.material.color = Color.Lerp(rr.material.color, hov ? fh : fc, 1f - Mathf.Exp(-14f * Time.deltaTime));
                }
            }
        }

        void ApplyAlphas()
        {
            if (subtitle != null) subtitle.alpha = subAlpha;
            if (subBgMat != null) { Color c = subBgMat.color; c.a = 0.62f * subAlpha; subBgMat.color = c; }
            if (hint != null) hint.alpha = hintAlpha;
            if (hintBgMat != null) { Color c = hintBgMat.color; c.a = 0.5f * hintAlpha; hintBgMat.color = c; }
            if (center != null) center.alpha = centerAlpha;
            if (centerBgMat != null) { Color c = centerBgMat.color; c.a = 0.0f * centerAlpha; centerBgMat.color = c; }
            if (subtitleBg != null) subtitleBg.enabled = subAlpha > 0.01f;
            if (hintBg != null) hintBg.enabled = hintAlpha > 0.01f;
            if (centerBg != null) centerBg.enabled = false;
        }

        // ------------------------------------------------------------------ subtitles
        public void Say(string speaker, string text)
        {
            string s = text;
            if (!string.IsNullOrEmpty(speaker))
            {
                string col = speaker == FriendName ? FriendColor : "#E8C77A";
                s = "<color=" + col + "><b>" + speaker + "</b></color>  " + text;
            }
            subtitle.text = s;
            subtitle.ForceMeshUpdate();
            float w = Mathf.Min(1.7f, Mathf.Max(0.5f, subtitle.preferredWidth));
            float hgt = Mathf.Max(0.07f, subtitle.preferredHeight);
            if (subtitleBg != null)
            {
                subtitleBg.transform.localScale = new Vector3(w + 0.12f, hgt + 0.07f, 1f);
            }
            subTarget = 1f;
        }

        public void ClearSay() { subTarget = 0f; }

        public IEnumerator SayFor(string speaker, string text, float seconds)
        {
            Say(speaker, text);
            yield return new WaitForSeconds(seconds);
            ClearSay();
            yield return new WaitForSeconds(0.35f);
        }

        /// <summary>Shows a sentence and keeps it until the player presses the Next button under it.</summary>
        public IEnumerator SayWait(string speaker, string text)
        {
            Say(speaker, text);
            if (nextRoot != null && subtitle != null)       // keep a clear gap between the sentence and the button, whatever its height
            {
                float hgt = Mathf.Max(0.07f, subtitle.preferredHeight);
                nextRoot.transform.localPosition = new Vector3(0f, -(hgt * 0.5f + 0.27f), 0f);
            }
            nextPressed = false;
            yield return new WaitForSeconds(0.6f);          // short guard: a late press cannot skip a sentence unread
            if (nextRoot != null) nextRoot.SetActive(true);
            if (nextBtn != null) nextBtn.SetInteractable(true);
            while (!nextPressed) yield return null;
            yield return new WaitForSeconds(0.2f);          // let the press animation play
            if (nextBtn != null) nextBtn.SetInteractable(false);
            if (nextRoot != null) nextRoot.SetActive(false);
            ClearSay();
            yield return new WaitForSeconds(0.3f);
        }

        public void Hint(string text)
        {
            hint.text = text;
            hint.ForceMeshUpdate();
            float w = Mathf.Min(1.7f, Mathf.Max(0.4f, hint.preferredWidth));
            float hgt = Mathf.Max(0.05f, hint.preferredHeight);
            if (hintBg != null) hintBg.transform.localScale = new Vector3(w + 0.1f, hgt + 0.05f, 1f);
            hintWanted = true;
            hintLeftHand = text.Contains("LEFT");
            if (handHint != null)
            {
                handHint.text = text;
                Vector2 pv = handHint.GetPreferredValues(text, 1.0f, 0f);
                float hw = Mathf.Min(1.0f, Mathf.Max(0.35f, pv.x));
                float hh = Mathf.Max(0.05f, pv.y);
                handHint.rectTransform.sizeDelta = new Vector2(hw + 0.02f, hh);
                if (handBg != null) handBg.transform.localScale = new Vector3(hw + 0.12f, hh + 0.06f, 1f);
                // a short buzz in the controller that carries the text, so the player knows to look at it
                if (OnHand())
                {
                    UnityEngine.XR.XRNode node = (hintLeftHand && rig.leftHand != null && rig.leftHand.gameObject.activeSelf)
                        ? UnityEngine.XR.XRNode.LeftHand
                        : (rig.PointerHand == rig.leftHand ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
                    UnityEngine.XR.InputDevice dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
                    if (dev.isValid) dev.SendHapticImpulse(0u, 0.35f, 0.15f);
                }
            }
        }

        public void ClearHint() { hintWanted = false; }

        // ------------------------------------------------------------------ centre panel
        public void ShowCenter(string text, float distance = 2.0f)
        {
            if (rig != null && rig.head != null && centerRoot != null)
            {
                Vector3 fwd = rig.head.forward; fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                fwd.Normalize();
                centerRoot.position = rig.head.position + fwd * distance;
                centerRoot.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            }
            center.text = text;
            centerTarget = 1f;
        }

        public void HideCenter() { centerTarget = 0f; }

        public bool CenterVisible { get { return centerAlpha > 0.05f; } }

        public void ShowChoice(string question, string a, string b, Action<int> callback)
        {
            if (choiceRoot == null) return;
            Vector3 fwd = rig.head.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            choiceRoot.localScale = Vector3.one * 1.6f;                 // 2.2 m away instead of 1.35 m, scaled to keep the same apparent size
            choiceRoot.position = rig.head.position + fwd * 2.2f + Vector3.down * 0.03f;
            choiceRoot.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            choiceQuestion.text = question;
            choiceAText.text = a;
            choiceBText.text = b;
            choiceCallback = callback;
            choiceRoot.gameObject.SetActive(true);
        }
    }
}
