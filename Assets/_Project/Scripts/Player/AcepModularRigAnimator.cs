using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Animator Modular 2D Part Rig 60+ FPS untuk karakter Acep di laut.
    /// Memakai 7 sprite potongan pixel-exact dari asset 64x64 asli (tanpa distorsi rotasi/clipping),
    /// dengan transisi damped-lerp mulus antar state (Idle, Swim, Sprint, Aim, Fire, Reel, CatchSuccess, CatchFail)
    /// serta Dynamic 360° Aim Tracking pada lengan dan helm.
    /// </summary>
    public class AcepModularRigAnimator : MonoBehaviour
    {
        private const string ResourcesFolder = "AcepRig";
        private const float PixelsPerUnit = 32f;

        // Pivot pixel asli tiap bagian pada kanvas 64x64 (Y-down), cocok persis dengan .meta masing-masing part
        private static readonly Vector2 TorsoPx    = new Vector2(31f, 38f);
        private static readonly Vector2 BackpackPx = new Vector2(20f, 35f);
        private static readonly Vector2 BackArmPx  = new Vector2(41f, 33f);
        private static readonly Vector2 LeftLegPx  = new Vector2(26f, 47f);
        private static readonly Vector2 RightLegPx = new Vector2(37f, 47f);
        private static readonly Vector2 FrontArmPx = new Vector2(22f, 33f);
        private static readonly Vector2 HeadPx     = new Vector2(31f, 26f);

        [Header("Override Sprite Part (Opsional - otomatis muat dari Resources/AcepRig)")]
        [SerializeField] private Sprite backpackSprite;
        [SerializeField] private Sprite backArmSprite;
        [SerializeField] private Sprite leftLegSprite;
        [SerializeField] private Sprite rightLegSprite;
        [SerializeField] private Sprite torsoSprite;
        [SerializeField] private Sprite frontArmSprite;
        [SerializeField] private Sprite headSprite;

        [Header("Kecepatan Blending & Gerak 60 FPS")]
        [SerializeField, Min(1f)] private float poseBlendSpeed = 14f;
        [SerializeField, Min(1f)] private float aimTrackSpeed = 20f;
        [SerializeField, Min(0.5f)] private float idleCycleFreq = 2.4f;
        [SerializeField, Min(1f)] private float swimCycleFreq = 7.2f;
        [SerializeField, Min(1f)] private float sprintCycleFreq = 11.8f;

        [Header("Sudut Pose Renang (Dave the Diver Horizontal)")]
        [SerializeField] private float swimTorsoAngle = -74f;
        [SerializeField] private float sprintTorsoAngle = -81f;
        [SerializeField] private float swimHeadCounterAngle = 62f;
        [SerializeField] private float sprintHeadCounterAngle = 66f;
        [SerializeField] private float swimKickAmplitude = 23f;
        [SerializeField] private float sprintKickAmplitude = 31f;

        [Header("Dynamic 360° Aim Tracking")]
        [SerializeField] private float maxHeadAimTilt = 16f;
        [SerializeField] private float fireRecoilTorsoKick = 14f;
        [SerializeField] private float mashTugTorsoKick = 9f;

        // Transform hirarki rig
        private Transform rigRoot;
        private Transform torsoPivot;
        private Transform backpackPivot;
        private Transform backArmPivot;
        private Transform leftLegPivot;
        private Transform rightLegPivot;
        private Transform frontArmPivot;
        private Transform headPivot;

        private SpriteRenderer[] partRenderers;
        private SpriteRenderer templateRenderer;

        // State sudut saat ini (diinterpolasi mulus 60+ FPS)
        private float curTorsoZ;
        private float curHeadZ;
        private float curBackpackZ;
        private float curFrontArmZ;
        private float curBackArmZ;
        private float curLeftLegZ;
        private float curRightLegZ;
        private Vector2 curTorsoOffset;

        private float animClock;
        private float fireImpulse;
        private float mashImpulse;
        private float reactionClock;
        private bool rigReady;

        public bool IsRigReady => rigReady;

        /// <summary>
        /// Membangun hirarki 7 part modular di bawah VisualRoot dan mewarisi material/sorting layer URP 2D.
        /// </summary>
        public bool InitializeRig(SpriteRenderer sourceTemplate, bool hideSourceRenderer = true)
        {
            templateRenderer = sourceTemplate != null ? sourceTemplate : GetComponent<SpriteRenderer>();

            LoadDefaultSpritesIfMissing();
            if (torsoSprite == null || headSprite == null)
            {
                Debug.LogWarning("[AcepModularRigAnimator] Sprite part di Resources/AcepRig belum ditemukan; tetap memakai sprite sheet bawaan.");
                rigReady = false;
                return false;
            }

            BuildOrReuseHierarchy();
            SyncMaterialAndSorting();

            if (hideSourceRenderer && templateRenderer != null)
            {
                templateRenderer.enabled = false;
            }

            rigReady = true;
            return true;
        }

        /// <summary>
        /// Memperbarui pose seluruh sendi secara mulus di frame rate penuh (60+ FPS).
        /// </summary>
        public void EvaluatePose(
            float dt,
            float udt,
            bool isMoving,
            bool isSprinting,
            bool isAiming,
            bool isReeling,
            bool isReacting,
            bool reactionWasSuccess,
            bool isFiringPose,
            bool facingRight,
            Vector2 worldAimDir)
        {
            if (!rigReady || torsoPivot == null) return;

            // Peluruhan impuls recoil & tarikan reel
            fireImpulse = Mathf.Lerp(fireImpulse, 0f, 1f - Mathf.Exp(-11f * udt));
            mashImpulse = Mathf.Lerp(mashImpulse, 0f, 1f - Mathf.Exp(-12f * udt));

            if (isReacting) reactionClock += udt;
            else reactionClock = 0f;

            // Hitung sudut bidik lokal relatif terhadap sisi hadap karakter (-80..+80 derajat)
            float aimPitchDeg = ComputeLocalAimPitchDeg(worldAimDir);

            // Target sudut sendi untuk state aktif
            float tgtTorsoZ = 0f;
            float tgtHeadZ = 0f;
            float tgtBackpackZ = 0f;
            float tgtFrontArmZ = 0f;
            float tgtBackArmZ = 0f;
            float tgtLeftLegZ = 0f;
            float tgtRightLegZ = 0f;
            Vector2 tgtTorsoOffset = Vector2.zero;

            float blendSpeed = poseBlendSpeed;

            if (isReeling)
            {
                // Menarik ikan: badan condong ke belakang + tarikan ritmis + lengan melacak sudut 360° ikan
                animClock += udt * 9.5f;
                float tugWave = Mathf.Sin(animClock) * 4.5f;
                tgtTorsoZ = 15f + tugWave + mashImpulse * mashTugTorsoKick;
                tgtHeadZ = Mathf.Clamp(-tgtTorsoZ * 0.55f + aimPitchDeg * 0.25f, -18f, 20f);
                tgtBackpackZ = -tugWave * 0.45f;

                float armTrack = 68f + aimPitchDeg * 0.78f - tgtTorsoZ * 0.85f;
                tgtBackArmZ = Mathf.Clamp(armTrack + 8f, -10f, 145f);
                tgtFrontArmZ = Mathf.Clamp(armTrack - 14f - mashImpulse * 14f, -20f, 130f);

                tgtLeftLegZ = 14f + tugWave * 0.6f;
                tgtRightLegZ = 24f + tugWave * 0.8f;
                tgtTorsoOffset = new Vector2(-0.06f - mashImpulse * 0.04f, 0f);
                blendSpeed = aimTrackSpeed;
            }
            else if (isAiming || isFiringPose)
            {
                // Membidik / menembak: tegak stabil + Dynamic 360° Aim Tracking pada kedua lengan & helm!
                animClock += udt * idleCycleFreq;
                float breath = Mathf.Sin(animClock);

                tgtTorsoZ = -3f + Mathf.Clamp(aimPitchDeg * 0.08f, -6f, 6f) + fireImpulse * fireRecoilTorsoKick;
                tgtHeadZ = Mathf.Clamp(aimPitchDeg * 0.24f - fireImpulse * 7f, -maxHeadAimTilt, maxHeadAimTilt);
                tgtBackpackZ = breath * 2f - fireImpulse * 6f;

                // Kedua lengan mengikuti sudut harpoon 360° dengan mulus
                tgtBackArmZ = Mathf.Clamp(76f + aimPitchDeg * 0.86f - tgtTorsoZ - fireImpulse * 14f, 5f, 155f);
                tgtFrontArmZ = Mathf.Clamp(56f + aimPitchDeg * 0.76f - tgtTorsoZ - fireImpulse * 18f, -12f, 135f);

                tgtLeftLegZ = -10f + breath * 3f + fireImpulse * 10f;
                tgtRightLegZ = 10f - breath * 3f + fireImpulse * 8f;
                tgtTorsoOffset = new Vector2(-fireImpulse * 0.07f, breath * 0.015f);
                blendSpeed = aimTrackSpeed;
            }
            else if (isReacting)
            {
                if (reactionWasSuccess)
                {
                    // Selebrasi tangkap sukses: loncat gembira + kedua tangan terangkat tinggi
                    float pop = Mathf.Sin(Mathf.Clamp01(reactionClock / 0.45f) * Mathf.PI);
                    tgtTorsoZ = 4f * pop;
                    tgtHeadZ = 6f * pop;
                    tgtBackpackZ = -6f * pop;
                    tgtBackArmZ = Mathf.Lerp(70f, 140f, pop);
                    tgtFrontArmZ = Mathf.Lerp(-20f, -62f, pop);
                    tgtLeftLegZ = -16f * pop;
                    tgtRightLegZ = 16f * pop;
                    tgtTorsoOffset = new Vector2(0f, 0.13f * pop);
                    blendSpeed = 18f;
                }
                else
                {
                    // Gagal tangkap: hentakan kaget lalu sedikit menunduk lemas
                    float t = Mathf.Clamp01(reactionClock / 0.48f);
                    float recoilPhase = Mathf.Clamp01(1f - t * 2.4f);
                    float droopPhase = Mathf.Clamp01((t - 0.3f) / 0.7f);

                    tgtTorsoZ = Mathf.Lerp(-7f * droopPhase, 15f, recoilPhase);
                    tgtHeadZ = Mathf.Lerp(-12f * droopPhase, -4f, recoilPhase);
                    tgtBackpackZ = -5f * recoilPhase;
                    tgtBackArmZ = Mathf.Lerp(-12f * droopPhase, 25f, recoilPhase);
                    tgtFrontArmZ = Mathf.Lerp(-10f * droopPhase, -18f, recoilPhase);
                    tgtLeftLegZ = Mathf.Lerp(4f, 16f, recoilPhase);
                    tgtRightLegZ = Mathf.Lerp(-4f, 22f, recoilPhase);
                    tgtTorsoOffset = new Vector2(-0.05f * recoilPhase, -0.04f * droopPhase);
                    blendSpeed = 16f;
                }
            }
            else if (isMoving)
            {
                // Berenang horizontal (Swim / Sprint) ala Dave the Diver — 60 FPS mulus tanpa putus!
                float freq = isSprinting ? sprintCycleFreq : swimCycleFreq;
                animClock += dt * freq;

                float kickSin = Mathf.Sin(animClock);
                float kickCos = Mathf.Cos(animClock);
                float kickAmp = isSprinting ? sprintKickAmplitude : swimKickAmplitude;
                float armAmp = isSprinting ? 26f : 18f;

                tgtTorsoZ = (isSprinting ? sprintTorsoAngle : swimTorsoAngle) + kickSin * (isSprinting ? 3.5f : 2.2f);
                // Helm mengimbangi rotasi torso agar visor tetap menghadap depan-kanan dengan manis
                tgtHeadZ = (isSprinting ? sprintHeadCounterAngle : swimHeadCounterAngle) - kickSin * 2.5f;
                tgtBackpackZ = -kickCos * (isSprinting ? 5f : 3f);

                // Kaki mengayuh bergantian di belakang pinggul + sedikit lag fase biar terasa organik di air
                tgtLeftLegZ = -8f + kickSin * kickAmp;
                tgtRightLegZ = -8f - kickSin * kickAmp;

                // Lengan mengayuh halus di sisi badan
                tgtFrontArmZ = 24f + kickCos * armAmp;
                tgtBackArmZ = 34f - kickCos * (armAmp * 0.9f);

                tgtTorsoOffset = new Vector2(0.02f, kickSin * (isSprinting ? 0.03f : 0.02f));
                blendSpeed = 13f;
            }
            else
            {
                // Idle tegak melayang santai di bawah air (kembali mulus 100% ke siluet asli)
                animClock += dt * idleCycleFreq;
                float waveA = Mathf.Sin(animClock);
                float waveB = Mathf.Sin(animClock - 0.8f); // secondary follow-through

                tgtTorsoZ = waveA * 2.2f;
                tgtHeadZ = -waveB * 2.5f;
                tgtBackpackZ = waveB * 2.5f;
                tgtFrontArmZ = -6f + waveB * 8f;
                tgtBackArmZ = 6f - waveB * 8f;
                tgtLeftLegZ = -5f + waveB * 7f;
                tgtRightLegZ = 5f - waveB * 7f;
                tgtTorsoOffset = new Vector2(0f, waveA * 0.025f);
                blendSpeed = 10f;
            }

            // Exponential frame-rate-independent damping (selalu licin di 60/120/144 FPS)
            float alpha = 1f - Mathf.Exp(-blendSpeed * udt);
            curTorsoZ    = Mathf.LerpAngle(curTorsoZ, tgtTorsoZ, alpha);
            curHeadZ     = Mathf.LerpAngle(curHeadZ, tgtHeadZ, alpha);
            curBackpackZ = Mathf.LerpAngle(curBackpackZ, tgtBackpackZ, alpha);
            curFrontArmZ = Mathf.LerpAngle(curFrontArmZ, tgtFrontArmZ, alpha);
            curBackArmZ  = Mathf.LerpAngle(curBackArmZ, tgtBackArmZ, alpha);
            curLeftLegZ  = Mathf.LerpAngle(curLeftLegZ, tgtLeftLegZ, alpha);
            curRightLegZ = Mathf.LerpAngle(curRightLegZ, tgtRightLegZ, alpha);
            curTorsoOffset = Vector2.Lerp(curTorsoOffset, tgtTorsoOffset, alpha);

            ApplyJointTransforms();
            SyncColorFromTemplate();
        }

        public void TriggerFireImpulse()
        {
            fireImpulse = 1f;
        }

        public void TriggerMashTug()
        {
            mashImpulse = 1f;
        }

        public void TriggerCatchReaction(bool success)
        {
            reactionClock = 0f;
            if (success)
            {
                SpawnCelebrationSparkles();
            }
        }

        /// <summary>
        /// Menghapus hirarki preview di Edit Mode jika diperlukan.
        /// </summary>
        public void RemoveRigChildren()
        {
            Transform existing = transform.Find("ModularRigRoot");
            if (existing != null)
            {
                if (Application.isPlaying) Destroy(existing.gameObject);
                else DestroyImmediate(existing.gameObject);
            }
            rigReady = false;
            if (templateRenderer != null)
            {
                templateRenderer.enabled = true;
            }
        }

        // ─────────────────────── INTERNAL SETUP ────────────────────────

        private void LoadDefaultSpritesIfMissing()
        {
            if (backpackSprite == null) backpackSprite = Resources.Load<Sprite>($"{ResourcesFolder}/acep_part_backpack");
            if (backArmSprite == null)  backArmSprite  = Resources.Load<Sprite>($"{ResourcesFolder}/acep_part_arm_back");
            if (leftLegSprite == null)  leftLegSprite  = Resources.Load<Sprite>($"{ResourcesFolder}/acep_part_leg_left");
            if (rightLegSprite == null) rightLegSprite = Resources.Load<Sprite>($"{ResourcesFolder}/acep_part_leg_right");
            if (torsoSprite == null)    torsoSprite    = Resources.Load<Sprite>($"{ResourcesFolder}/acep_part_torso");
            if (frontArmSprite == null) frontArmSprite = Resources.Load<Sprite>($"{ResourcesFolder}/acep_part_arm_front");
            if (headSprite == null)     headSprite     = Resources.Load<Sprite>($"{ResourcesFolder}/acep_part_head");
        }

        private void BuildOrReuseHierarchy()
        {
            Transform existing = transform.Find("ModularRigRoot");
            if (existing != null)
            {
                if (Application.isPlaying) Destroy(existing.gameObject);
                else DestroyImmediate(existing.gameObject);
            }

            GameObject rootObj = new GameObject("ModularRigRoot");
            rigRoot = rootObj.transform;
            rigRoot.SetParent(transform, false);
            rigRoot.localPosition = Vector3.zero;
            rigRoot.localRotation = Quaternion.identity;
            rigRoot.localScale = Vector3.one;

            Vector3 torsoLocalPos = PixelToLocalOffset(TorsoPx, new Vector2(32f, 32f));
            SpriteRenderer torsoSr;
            torsoPivot = CreatePartNode("TorsoPivot", rigRoot, torsoLocalPos, torsoSprite, out torsoSr);

            SpriteRenderer backpackSr, backArmSr, leftLegSr, rightLegSr, frontArmSr, headSr;
            backpackPivot = CreatePartNode("BackpackPivot", torsoPivot, PixelToLocalOffset(BackpackPx, TorsoPx), backpackSprite, out backpackSr);
            backArmPivot  = CreatePartNode("BackArmPivot",  torsoPivot, PixelToLocalOffset(BackArmPx,  TorsoPx), backArmSprite,  out backArmSr);
            rightLegPivot = CreatePartNode("RightLegPivot", torsoPivot, PixelToLocalOffset(RightLegPx, TorsoPx), rightLegSprite, out rightLegSr);
            leftLegPivot  = CreatePartNode("LeftLegPivot",  torsoPivot, PixelToLocalOffset(LeftLegPx,  TorsoPx), leftLegSprite,  out leftLegSr);
            frontArmPivot = CreatePartNode("FrontArmPivot", torsoPivot, PixelToLocalOffset(FrontArmPx, TorsoPx), frontArmSprite, out frontArmSr);
            headPivot     = CreatePartNode("HeadPivot",     torsoPivot, PixelToLocalOffset(HeadPx,     TorsoPx), headSprite,     out headSr);

            // Urutan render belakang -> depan
            partRenderers = new SpriteRenderer[]
            {
                backpackSr, // -3
                backArmSr,  // -2
                rightLegSr, // -2
                leftLegSr,  // -1
                torsoSr,    //  0
                frontArmSr, // +1
                headSr      // +2
            };
        }

        private static Transform CreatePartNode(string nodeName, Transform parent, Vector3 localPos, Sprite sprite, out SpriteRenderer sr)
        {
            GameObject go = new GameObject(nodeName);
            Transform tr = go.transform;
            tr.SetParent(parent, false);
            tr.localPosition = localPos;
            tr.localRotation = Quaternion.identity;
            tr.localScale = Vector3.one;

            sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            return tr;
        }

        private void SyncMaterialAndSorting()
        {
            if (partRenderers == null || partRenderers.Length < 7) return;

            Material mat = templateRenderer != null ? templateRenderer.sharedMaterial : null;
            int layerId = templateRenderer != null ? templateRenderer.sortingLayerID : SortingLayer.NameToID("Entities");
            int baseOrder = templateRenderer != null ? templateRenderer.sortingOrder : 0;
            Color tint = templateRenderer != null ? templateRenderer.color : Color.white;

            int[] relativeOrders = { -3, -2, -2, -1, 0, 1, 2 };
            for (int i = 0; i < partRenderers.Length; i++)
            {
                SpriteRenderer sr = partRenderers[i];
                if (sr == null) continue;
                if (mat != null) sr.sharedMaterial = mat;
                sr.sortingLayerID = layerId;
                sr.sortingOrder = baseOrder + relativeOrders[i];
                sr.color = tint;
            }
        }

        private void SyncColorFromTemplate()
        {
            if (templateRenderer == null || partRenderers == null) return;
            Color tint = templateRenderer.color;
            for (int i = 0; i < partRenderers.Length; i++)
            {
                if (partRenderers[i] != null && partRenderers[i].color != tint)
                {
                    partRenderers[i].color = tint;
                }
            }
        }

        private void ApplyJointTransforms()
        {
            Vector3 restTorso = PixelToLocalOffset(TorsoPx, new Vector2(32f, 32f));
            torsoPivot.localPosition = restTorso + new Vector3(curTorsoOffset.x, curTorsoOffset.y, 0f);
            torsoPivot.localRotation = Quaternion.Euler(0f, 0f, curTorsoZ);

            backpackPivot.localRotation = Quaternion.Euler(0f, 0f, curBackpackZ);
            backArmPivot.localRotation  = Quaternion.Euler(0f, 0f, curBackArmZ);
            leftLegPivot.localRotation  = Quaternion.Euler(0f, 0f, curLeftLegZ);
            rightLegPivot.localRotation = Quaternion.Euler(0f, 0f, curRightLegZ);
            frontArmPivot.localRotation = Quaternion.Euler(0f, 0f, curFrontArmZ);
            headPivot.localRotation     = Quaternion.Euler(0f, 0f, curHeadZ);
        }

        private static float ComputeLocalAimPitchDeg(Vector2 worldAimDir)
        {
            if (worldAimDir.sqrMagnitude < 0.0001f) return 0f;
            float pitch = Mathf.Atan2(worldAimDir.y, Mathf.Max(0.001f, Mathf.Abs(worldAimDir.x))) * Mathf.Rad2Deg;
            return Mathf.Clamp(pitch, -80f, 80f);
        }

        private static Vector3 PixelToLocalOffset(Vector2 pixelPos, Vector2 originPixel)
        {
            // Konversi koordinat PNG (Y-down) ke Unity local units (Y-up, 32 PPU)
            float dx = (pixelPos.x - originPixel.x) / PixelsPerUnit;
            float dy = (originPixel.y - pixelPos.y) / PixelsPerUnit;
            return new Vector3(dx, dy, 0f);
        }

        private void SpawnCelebrationSparkles()
        {
            GameObject fxObj = new GameObject("AcepCatchSparkles");
            fxObj.transform.position = transform.position + new Vector3(0f, 0.55f, 0f);

            ParticleSystem ps = fxObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = false;
            main.duration = 0.45f;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.startColor = new Color(1f, 0.90f, 0.35f, 1f);
            main.gravityModifier = -0.15f;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 10) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.35f;

            var renderer = fxObj.GetComponent<ParticleSystemRenderer>();
            int fgLayer = SortingLayer.NameToID("ForegroundVFX");
            renderer.sortingLayerID = fgLayer != 0 ? fgLayer : (templateRenderer != null ? templateRenderer.sortingLayerID : 0);
            renderer.sortingOrder = 15;
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
            renderer.material = new Material(shader);

            ps.Play();
            Destroy(fxObj, 1f);
        }
    }
}
