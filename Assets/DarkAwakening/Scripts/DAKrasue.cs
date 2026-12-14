using System.Collections;
using UnityEngine;

namespace DarkAwakening
{
    /// <summary>
    /// Controls the floating Krasue. The imported FBX is Z-up (hair streams to +Y, entrails hang down along Z),
    /// so the builder puts it under 'Model' with a fixed rotation. The head sits at 'headOffset' above the root
    /// and we position the creature by where its HEAD should be.
    /// </summary>
    public class DAKrasue : MonoBehaviour
    {
        public Transform model;
        public Animator animator;
        public Light glow;
        public Transform glowTransform;     // follows the head, on the side facing the player
        public Transform auraTransform;     // soft red halo behind the head, facing the player
        public Transform chestTransform;    // dim coloured orb inside her torso, fades in when she appears
        Material chestMat; Color chestBase; float chestT;
        public Vector3 headOffset = new Vector3(0f, 1.47f, 0f);
        public float bobAmplitude = 0.05f;
        public float modelYawOffset = 0f;       // tweak in the Inspector if she faces the wrong way

        Vector3 basePos;
        Quaternion faceRot = Quaternion.identity;
        Quaternion targetRot = Quaternion.identity;
        float seed;
        float intensityTarget = 1f;

        public int interiorMask = 0;         // layer mask of the house interior (set by the builder)
        public bool showOrbs = false;       // false = no halo behind the head (the dim torso orb is always shown)

        void Awake()
        {
            seed = Random.value * 20f;
            if (!showOrbs)
            {
                if (auraTransform != null) auraTransform.gameObject.SetActive(false);     // the halo behind the head stays off; the torso orb stays
            }
            if (model != null) model.localRotation = Quaternion.Euler(-90f, modelYawOffset, 0f);
        }

        public void Show(bool v)
        {
            if (v && !gameObject.activeSelf) chestT = 0f;      // the torso glow fades in each time she arrives
            gameObject.SetActive(v);
            if (v) { LightInterior(false); SetStyle(true, new Color(1f, 0.1f, 0.06f), true); Play("idle"); }
        }

        public void PlaceHead(Vector3 headPos, Vector3 facing)
        {
            basePos = headPos;
            SetFacing(facing, true);
            Apply();
        }

        public void SetFacing(Vector3 dir, bool instant)
        {
            if (dir.sqrMagnitude < 0.0001f) return;
            Vector3 d = dir.normalized;
            // limit pitch so she never looks straight up/down
            d.y = Mathf.Clamp(d.y, -0.45f, 0.45f);
            targetRot = Quaternion.LookRotation(d.normalized, Vector3.up);
            if (instant) faceRot = targetRot;
        }

        Material auraMat; Color auraBase;

        void Update()
        {
            faceRot = Quaternion.Slerp(faceRot, targetRot, 1f - Mathf.Exp(-6f * Time.deltaTime));
            Apply();
            Camera cam = Camera.main;
            if (glow != null)
            {
                float f = 0.8f + 0.2f * Mathf.PerlinNoise(Time.time * 6f, seed);
                float dp = cam != null ? (cam.transform.position - basePos).magnitude : 3f;
                float near = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01((dp - 1.0f) / 3f));          // the closer she is to the player, the less she lights the room
                // the light stays ON her: outdoors it only reaches her own body (1.3 m), so it never paints a house, fence or tree behind her red;
                // while hiding (interior lit) it reaches further so it glints on the walls as a guide
                glow.range = Mathf.Lerp(glow.range, interiorLit ? Mathf.Lerp(1.0f, 3.0f, Mathf.Clamp01((dp - 1.2f) / 3.3f)) : 1.3f, 1f - Mathf.Exp(-6f * Time.deltaTime));
                glow.color = Color.Lerp(glow.color, lightColor, 1f - Mathf.Exp(-6f * Time.deltaTime));
                glow.intensity = Mathf.Lerp(glow.intensity, 3.4f * intensityTarget * f * near, 1f - Mathf.Exp(-8f * Time.deltaTime));
            }
        }

        // Her light and orb are placed from the REAL skinned mesh: a few sample vertices of the head (bone Bone01) and of the chest
        // (bone Bone06) are skinned by hand every frame (same maths as the GPU), and their centres are where the light and orb go.
        // Bone transforms alone drift away from the visible body when the animation plays, this cannot.
        SkinnedMeshRenderer skin;
        Mesh skinMesh;
        Matrix4x4[] bindPoses;
        Transform[] skinBones;
        BoneWeight[] sampWeights;
        Vector3[] sampVerts;
        int headCount, chestCount;            // samples [0..headCount) = head, [headCount..headCount+chestCount) = chest
        bool skinTried;
        Vector3 curBob;

        void FindSkin()
        {
            if (skinTried) return;
            skinTried = true;
            try
            {
                int best = -1;
                foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r.sharedMesh == null || r.bones == null) continue;
                    if (r.bones.Length > best) { best = r.bones.Length; skin = r; }
                }
                if (skin == null) return;
                skinMesh = skin.sharedMesh;
                skinBones = skin.bones;
                bindPoses = skinMesh.bindposes;
                Vector3[] v = skinMesh.vertices;
                BoneWeight[] w = skinMesh.boneWeights;
                if (v == null || w == null || v.Length == 0 || w.Length != v.Length) { skin = null; return; }
                var head = new System.Collections.Generic.List<int>();
                var chest = new System.Collections.Generic.List<int>();
                for (int i = 0; i < v.Length; i++)
                {
                    if (w[i].weight0 < 0.5f) continue;
                    int bi = w[i].boneIndex0;
                    if (bi < 0 || bi >= skinBones.Length || skinBones[bi] == null) continue;
                    string n = skinBones[bi].name;
                    if (n == "Bone01") head.Add(i);
                    else if (n == "Bone06") chest.Add(i);
                }
                if (head.Count == 0 || chest.Count == 0) { skin = null; return; }
                int hs = Mathf.Max(1, head.Count / 80), cs = Mathf.Max(1, chest.Count / 60);
                var iv = new System.Collections.Generic.List<Vector3>();
                var iw = new System.Collections.Generic.List<BoneWeight>();
                for (int i = 0; i < head.Count; i += hs) { iv.Add(v[head[i]]); iw.Add(w[head[i]]); }
                headCount = iv.Count;
                for (int i = 0; i < chest.Count; i += cs) { iv.Add(v[chest[i]]); iw.Add(w[chest[i]]); }
                chestCount = iv.Count - headCount;
                sampVerts = iv.ToArray();
                sampWeights = iw.ToArray();
            }
            catch (System.Exception) { skin = null; }       // mesh not readable: fall back to the anchor
        }

        Vector3 SkinPoint(int i)
        {
            BoneWeight bw = sampWeights[i];
            Vector3 v = sampVerts[i];
            Vector3 r = Vector3.zero;
            float tot = 0f;
            for (int k = 0; k < 4; k++)
            {
                int bi; float wt;
                switch (k) { case 0: bi = bw.boneIndex0; wt = bw.weight0; break; case 1: bi = bw.boneIndex1; wt = bw.weight1; break; case 2: bi = bw.boneIndex2; wt = bw.weight2; break; default: bi = bw.boneIndex3; wt = bw.weight3; break; }
                if (wt <= 0f || bi < 0 || bi >= skinBones.Length || skinBones[bi] == null) continue;
                r += wt * skinBones[bi].localToWorldMatrix.MultiplyPoint3x4(bindPoses[bi].MultiplyPoint3x4(v));
                tot += wt;
            }
            return tot > 0.0001f ? r / tot : skin.transform.TransformPoint(v);
        }

        // After the animation has run: hang the light and the orb on the visible body. The model itself is not moved.
        void LateUpdate()
        {
            Vector3 want = basePos + curBob;
            FindSkin();
            Vector3 chestWorld = want + Vector3.down * 0.40f;
            if (skin != null)
            {
                Vector3 hc = Vector3.zero, cc = Vector3.zero;
                for (int i = 0; i < headCount; i++) hc += SkinPoint(i);
                for (int i = 0; i < chestCount; i++) cc += SkinPoint(headCount + i);
                hc /= headCount; cc /= chestCount;
                if ((hc - want).sqrMagnitude < 6.25f) { want = hc; chestWorld = (cc - want).sqrMagnitude < 4f ? cc : want + Vector3.down * 0.40f; }
            }
            Camera cam = Camera.main;
            Vector3 toCam = cam != null ? cam.transform.position - want : Vector3.back;
            float d = toCam.magnitude;
            Vector3 dir = d > 0.01f ? toCam / d : Vector3.back;
            if (glowTransform != null) glowTransform.position = Vector3.Lerp(want, chestWorld, 0.35f) + dir * Mathf.Min(0.10f, d * 0.3f);   // inside her, between head and chest, just in front of her skin
            if (auraTransform != null)
            {
                auraTransform.position = want - dir * 0.12f;
                if (auraMat == null) { Renderer ar = auraTransform.GetComponent<Renderer>(); if (ar != null) { auraMat = ar.material; auraBase = auraMat.color; } }
                if (auraMat != null) { Color ac = auraBase; ac.a *= Mathf.Clamp01(1.3f - d / 4.5f); auraMat.color = ac; }
                if (cam != null) auraTransform.rotation = Quaternion.LookRotation(auraTransform.position - cam.transform.position, Vector3.up);
            }
            if (chestTransform != null)
            {
                chestT += Time.deltaTime;
                chestTransform.position = chestWorld + dir * 0.05f;       // on her chest (the real torso bone)
                if (cam != null) chestTransform.rotation = Quaternion.LookRotation(chestTransform.position - cam.transform.position, Vector3.up);
                if (chestMat == null) { Renderer cr = chestTransform.GetComponent<Renderer>(); if (cr != null) { chestMat = cr.material; chestBase = chestMat.color; } }
                if (chestMat != null)
                {
                    float d2 = cam != null ? (cam.transform.position - chestTransform.position).magnitude : 3f;
                    orbAlpha = Mathf.MoveTowards(orbAlpha, orbTarget, Time.deltaTime * 1.5f);
                    float fade = Mathf.SmoothStep(0f, 1f, chestT / 1.8f) * Mathf.Clamp01(1.25f - d2 / 6f) * orbAlpha;
                    float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 2.1f + seed);
                    Color cc = chestBase; cc.a *= fade * pulse; chestMat.color = cc;
                }
            }
        }

        void Apply()
        {
            Vector3 bob = new Vector3(Mathf.Sin(Time.time * 0.9f + seed) * 0.03f,
                                      Mathf.Sin(Time.time * 1.7f + seed) * bobAmplitude,
                                      Mathf.Cos(Time.time * 1.1f + seed) * 0.03f);
            curBob = bob;
            transform.rotation = faceRot;
            transform.position = basePos + bob - faceRot * headOffset;
        }

        public Vector3 HeadPosition { get { return basePos; } }

        public void SetGlow(float k) { intensityTarget = k; }

        // look of her light: showOrb = the dim orb on her chest; lightColor = colour of the light on her face.
        Color lightColor = new Color(1f, 0.1f, 0.06f);
        float orbAlpha = 1f, orbTarget = 1f;
        public void SetStyle(bool showOrb, Color color, bool instant = false)
        {
            orbTarget = showOrb ? 1f : 0f;
            lightColor = color;
            if (instant) { orbAlpha = orbTarget; if (glow != null) glow.color = color; }
        }

        /// <summary>false (default): her red light only touches Krasue and the outdoors, never the house walls, shutters or window frame
        /// around her. true: it also bleeds into the house (used while hiding, as a red glint that shows where she is).</summary>
        bool interiorLit;
        public void LightInterior(bool on)
        {
            interiorLit = on;
            if (glow == null) return;
            glow.cullingMask = (on || interiorMask == 0) ? ~0 : ~interiorMask;
        }

        public void Play(string state)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            animator.CrossFade(state, 0.15f);
        }

        public IEnumerator MoveHead(Vector3 to, float seconds)
        {
            Vector3 from = basePos;
            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / Mathf.Max(0.01f, seconds));
                basePos = Vector3.Lerp(from, to, k);
                yield return null;
            }
            basePos = to;
        }

        /// <summary>Quick strike toward a point and back (jump-scare).</summary>
        public IEnumerator Lunge(Vector3 strikePoint, float inSeconds, float outSeconds)
        {
            Vector3 from = basePos;
            float t = 0f;
            while (t < inSeconds)
            {
                t += Time.deltaTime;
                float k = t / Mathf.Max(0.01f, inSeconds);
                basePos = Vector3.Lerp(from, strikePoint, k * k);
                yield return null;
            }
            basePos = strikePoint;
            t = 0f;
            while (t < outSeconds)
            {
                t += Time.deltaTime;
                basePos = Vector3.Lerp(strikePoint, from, Mathf.SmoothStep(0f, 1f, t / Mathf.Max(0.01f, outSeconds)));
                yield return null;
            }
            basePos = from;
        }
    }
}
