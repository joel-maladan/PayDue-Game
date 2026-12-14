using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Animator Pseudo-3D Layered 2.5D ("Hamburger") 60+ FPS untuk karakter Acep di laut (scene Awal).
    ///
    /// Konsep:
    /// - 17 SpriteRenderer pixel-art 32 PPU berlapis (Kepala 4 layer, Torso 3 irisan + Pouch + Backpack,
    ///   2 Lengan 2-segmen, 2 Kaki 2-segmen) diposisikan dalam ruang 3D lokal (x, y, z).
    /// - Setiap frame, pose 3D diputar mulus (Yaw 3D turnaround lewat depan, Pitch kedalaman saat naik/tukik,
    ///   dan Streamline Roll 8-arah) lalu diproyeksikan ke 2D dengan dynamic sortingOrder (zero-GC).
    /// - Dilengkapi paralaks bola helm 4-layer, 5 ekspresi wajah otomatis + auto-blink, serta
    ///   2-Hand Harpoon Grip (tangan depan di depan gagang, tangan belakang menyangga laras).
    /// </summary>
    public class AcepLayeredRigAnimator : MonoBehaviour
    {
        public enum FaceExpression
        {
            Normal,
            Blink,
            Focus,
            Struggle,
            Happy,
            Shock
        }

        public enum PreviewPose
        {
            IdleFront34,
            FrontZero,
            SwimRight,
            SwimLeft,
            DiveDownRight,
            ClimbUpRight,
            AimRight,
            ReelStruggle,
            CatchSuccess,
            CatchFail
        }

        private const string ResourcesFolder = "AcepLayeredRig";
        private const float PPU = 32f;
        private const float Px = 1f / PPU; // 0.03125 units per pixel
        private const int PartCount = 17;

        // Indeks tetap untuk 17 part (zero-allocation array)
        private const int IdxBackpack    = 0;
        private const int IdxTorsoHip    = 1;
        private const int IdxTorsoMid    = 2;
        private const int IdxTorsoChest  = 3;
        private const int IdxChestPack   = 4;
        private const int IdxLeftThigh   = 5;
        private const int IdxLeftBoot    = 6;
        private const int IdxRightThigh  = 7;
        private const int IdxRightBoot   = 8;
        private const int IdxLeftArmUp   = 9;
        private const int IdxLeftHand    = 10;
        private const int IdxRightArmUp  = 11;
        private const int IdxRightHand   = 12;
        private const int IdxHelmetDome  = 13;
        private const int IdxHeadWindow  = 14;
        private const int IdxFace        = 15;
        private const int IdxHelmetGloss = 16;

        private static readonly string[] PartNames =
        {
            "Backpack", "TorsoHip", "TorsoMid", "TorsoChest", "ChestPack",
            "LeftThigh", "LeftBoot", "RightThigh", "RightBoot",
            "LeftArmUpper", "LeftHand", "RightArmUpper", "RightHand",
            "HelmetDome", "HeadWindow", "Face", "HelmetGloss"
        };

        [Header("Override Sprite Slices (Opsional - otomatis muat dari Resources/AcepLayeredRig)")]
        [SerializeField] private Sprite helmetDomeSprite;
        [SerializeField] private Sprite headWindowSprite;
        [SerializeField] private Sprite helmetGlossSprite;
        [SerializeField] private Sprite faceNormalSprite;
        [SerializeField] private Sprite faceBlinkSprite;
        [SerializeField] private Sprite faceFocusSprite;
        [SerializeField] private Sprite faceStruggleSprite;
        [SerializeField] private Sprite faceHappySprite;
        [SerializeField] private Sprite faceShockSprite;
        [SerializeField] private Sprite torsoChestSprite;
        [SerializeField] private Sprite torsoMidSprite;
        [SerializeField] private Sprite torsoHipSprite;
        [SerializeField] private Sprite chestPackSprite;
        [SerializeField] private Sprite backpackSprite;
        [SerializeField] private Sprite armUpperSprite;
        [SerializeField] private Sprite handSprite;
        [SerializeField] private Sprite thighSprite;
        [SerializeField] private Sprite bootSprite;

        [Header("Kecepatan Transisi & 3D Turnaround")]
        [Tooltip("Kecepatan putar yaw 3D saat berbelok kiri ↔ kanan melewati depan")]
        [SerializeField, Min(2f)] private float yawTurnSpeed = 13f;
        [Tooltip("Kecepatan interpolasi kemiringan streamline 8-arah & pitch 3D")]
        [SerializeField, Min(2f)] private float tiltBlendSpeed = 12f;
        [Tooltip("Kecepatan interpolasi seluruh sendi (kaki, tangan, wajah)")]
        [SerializeField, Min(2f)] private float poseBlendSpeed = 15f;
        [Tooltip("Kecepatan kepala/tangan melacak arah bidik 360°")]
        [SerializeField, Min(2f)] private float aimTrackSpeed = 22f;

        [Header("Sudut Perspektif 2.5D")]
        [Tooltip("Sudut yaw saat idle (3/4 depan)")]
        [SerializeField, Range(10f, 55f)] private float idleYawDeg = 32f;
        [Tooltip("Sudut yaw saat berenang horizontal (wajah tetap terbaca manis)")]
        [SerializeField, Range(30f, 75f)] private float swimYawDeg = 58f;
        [Tooltip("Sudut yaw saat membidik / menarik ikan")]
        [SerializeField, Range(20f, 65f)] private float aimYawDeg = 46f;
        [Tooltip("Kemiringan streamline dasar saat berenang horizontal")]
        [SerializeField, Range(45f, 82f)] private float swimBaseRollDeg = 68f;
        [Tooltip("Kemiringan streamline saat sprint")]
        [SerializeField, Range(50f, 86f)] private float sprintBaseRollDeg = 76f;
        [Tooltip("Kedalaman pitch 3D saat mendongak naik / menukik turun")]
        [SerializeField, Range(0f, 35f)] private float verticalDepthPitchDeg = 22f;

        [Header("Siklus Gerak Bawah Air")]
        [SerializeField, Min(0.5f)] private float idleCycleFreq = 2.3f;
        [SerializeField, Min(1f)] private float swimCycleFreq = 7.4f;
        [SerializeField, Min(1f)] private float sprintCycleFreq = 12.0f;
        [SerializeField, Range(0.5f, 2f)] private float depthPerspectiveScale = 1.0f;

        [Header("2-Hand Harpoon Grip")]
        [Tooltip("Offset titik gagang belakang relatif terhadap HarpoonPivot sepanjang arah laras (unit)")]
        [SerializeField] private float harpoonHandleOffset = 0.04f;
        [Tooltip("Offset titik penyangga depan (foregrip) sepanjang arah laras (unit)")]
        [SerializeField] private float harpoonForegripOffset = 0.36f;
        [Tooltip("Offset vertikal grip di bawah garis laras (unit)")]
        [SerializeField] private float harpoonGripDownOffset = 0.07f;

        [Header("Auto-Blink & Ekspresi")]
        [SerializeField] private float minBlinkInterval = 2.6f;
        [SerializeField] private float maxBlinkInterval = 5.2f;
        [SerializeField] private float blinkDuration = 0.11f;

        // Hirarki & renderer
        private Transform rigRoot;
        private readonly Transform[] partTransforms = new Transform[PartCount];
        private readonly SpriteRenderer[] partRenderers = new SpriteRenderer[PartCount];
        private readonly float[] partDepthZ = new float[PartCount];
        private readonly int[] sortOrderIndices = new int[PartCount];
        private SpriteRenderer templateRenderer;
        private bool rigReady;

        // State animasi 3D saat ini (damped smooth 60+ FPS)
        private float curYawDeg = 32f;
        private float curPitchDeg;
        private float curRollDeg;
        private float curSwimBlend;
        private float curSprintBlend;
        private float curAimBlend;
        private float curReelBlend;
        private float curHeadLookX;
        private float curHeadLookY;
        private float curSpineWaveAmp;
        private float animClock;
        private float reactionClock;
        private float fireImpulse;
        private float mashImpulse;

        // State auto-blink
        private float blinkCooldown = 3.2f;
        private float blinkTimer;
        private FaceExpression currentExpression = FaceExpression.Normal;

        // Rekomendasi sorting order agar HarpoonGun selalu pas di antara tangan belakang & tangan depan
        private int recommendedHarpoonSortingOffset = 6;
        private bool hasTwoHandGripActive;

        public bool IsRigReady => rigReady;
        public int RecommendedHarpoonSortingOffset => recommendedHarpoonSortingOffset;
        public bool HasTwoHandGripActive => hasTwoHandGripActive;
        public FaceExpression CurrentExpression => currentExpression;

        /// <summary>
        /// Membangun hirarki 17-layer 2.5D di bawah VisualRoot dan menyelaraskan material/sorting URP 2D.
        /// </summary>
        public bool InitializeRig(SpriteRenderer sourceTemplate, bool hideSourceRenderer = true)
        {
            templateRenderer = sourceTemplate != null ? sourceTemplate : GetComponent<SpriteRenderer>();

            LoadDefaultSpritesIfMissing();
            if (helmetDomeSprite == null || torsoMidSprite == null || headWindowSprite == null)
            {
                Debug.LogWarning("[AcepLayeredRigAnimator] Sprite slice di Resources/AcepLayeredRig belum lengkap.");
                rigReady = false;
                return false;
            }

            BuildOrReuseHierarchy();
            SyncMaterialAndBaseSorting();

            if (hideSourceRenderer && templateRenderer != null)
            {
                templateRenderer.enabled = false;
            }

            rigReady = true;
            // Evaluasi pose awal idle 3/4 agar tidak menumpuk di origin pada frame 0
            ApplyPreviewPose(PreviewPose.IdleFront34);
            return true;
        }

        /// <summary>
        /// Memperbarui seluruh 17 slice 2.5D secara mulus (60+ FPS) lengkap dengan 3D turn,
        /// streamline 8-arah, ekspresi wajah, 2-Hand Harpoon Grip, dan dynamic sortingOrder.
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
            Vector2 moveDir,
            Vector2 worldAimDir,
            Transform harpoonPivot,
            bool harpoonVisible)
        {
            if (!rigReady || rigRoot == null) return;

            // 1. Decay impuls recoil & mash
            fireImpulse = Mathf.Lerp(fireImpulse, 0f, 1f - Mathf.Exp(-11f * udt));
            mashImpulse = Mathf.Lerp(mashImpulse, 0f, 1f - Mathf.Exp(-12f * udt));

            if (isReacting) reactionClock += udt;
            else reactionClock = 0f;

            // 2. Clock siklus organik (pause/melambat elegan saat slow-mo kecuali saat aiming/reeling pakai udt)
            float freq = isReeling ? 10.5f
                : isSprinting ? sprintCycleFreq
                : (isMoving && !isAiming) ? swimCycleFreq
                : idleCycleFreq;
            float clockStep = (isReeling || isAiming || isFiringPose) ? udt : dt;
            animClock += clockStep * freq;

            // 3. Tentukan target orientasi 3D (Yaw turnaround, Streamline Roll Z, Depth Pitch X)
            float facingSign = facingRight ? 1f : -1f;
            bool isSwimmingPose = isMoving && !isAiming && !isReeling && !isReacting && !isFiringPose;

            float tgtYawDeg;
            float tgtRollDeg = 0f;
            float tgtPitchDeg = 0f;
            float tgtLookX = 0f;
            float tgtLookY = 0f;

            Vector2 safeMoveDir = moveDir.sqrMagnitude > 0.001f ? moveDir.normalized : new Vector2(facingSign, 0f);
            Vector2 safeAimDir = worldAimDir.sqrMagnitude > 0.001f ? worldAimDir.normalized : new Vector2(facingSign, 0f);

            if (isReeling)
            {
                float aimSign = Mathf.Abs(safeAimDir.x) > 0.08f ? Mathf.Sign(safeAimDir.x) : facingSign;
                float tugWave = Mathf.Sin(animClock) * 5f;
                tgtYawDeg = aimSign * (aimYawDeg - 6f);
                // Condong mundur melawan tarikan ikan!
                tgtRollDeg = aimSign * (14f + tugWave + mashImpulse * 11f);
                tgtPitchDeg = -8f - mashImpulse * 6f;
                tgtLookX = Mathf.Clamp(safeAimDir.x, -1f, 1f);
                tgtLookY = Mathf.Clamp(safeAimDir.y, -0.85f, 0.85f);
            }
            else if (isAiming || isFiringPose)
            {
                float aimHoriz = Mathf.Abs(safeAimDir.x);
                float aimSign = aimHoriz > 0.06f ? Mathf.Sign(safeAimDir.x) : facingSign;
                // Semakin lurus ke atas/bawah bidikannya, badan agak menghadap depan agar tampak natural
                tgtYawDeg = aimSign * Mathf.Lerp(20f, aimYawDeg, Mathf.Clamp01(aimHoriz * 1.35f));
                tgtRollDeg = aimSign * (-3f + fireImpulse * 14f) + safeAimDir.y * aimSign * 6f;
                tgtPitchDeg = -safeAimDir.y * 14f - fireImpulse * 8f;
                tgtLookX = Mathf.Clamp(safeAimDir.x, -1f, 1f);
                tgtLookY = Mathf.Clamp(safeAimDir.y, -0.9f, 0.9f);
            }
            else if (isReacting)
            {
                if (reactionWasSuccess)
                {
                    float pop = Mathf.Sin(Mathf.Clamp01(reactionClock / 0.48f) * Mathf.PI);
                    // Menghadap gembira ke arah kamera!
                    tgtYawDeg = facingSign * Mathf.Lerp(idleYawDeg, 6f, pop);
                    tgtRollDeg = Mathf.Sin(reactionClock * 16f) * 6f * pop;
                    tgtPitchDeg = -10f * pop;
                    tgtLookX = 0f;
                    tgtLookY = 0.25f * pop;
                }
                else
                {
                    float t = Mathf.Clamp01(reactionClock / 0.48f);
                    float recoil = Mathf.Clamp01(1f - t * 2.2f);
                    float droop = Mathf.Clamp01((t - 0.25f) / 0.75f);
                    tgtYawDeg = facingSign * Mathf.Lerp(26f, 12f, droop);
                    tgtRollDeg = facingSign * (recoil * 14f - droop * 6f);
                    tgtPitchDeg = droop * 14f - recoil * 8f;
                    tgtLookX = facingSign * 0.2f;
                    tgtLookY = -0.35f * droop;
                }
            }
            else if (isSwimmingPose)
            {
                float horizAbs = Mathf.Abs(safeMoveDir.x);
                float vert = safeMoveDir.y;

                // Yaw: saat berenang horizontal ~58° (wajah tetap manis terbaca); saat naik/turun lurus agak memutar ke 3/4 depan
                float swimYawMag = Mathf.Lerp(28f, swimYawDeg, Mathf.Clamp01(horizAbs * 1.4f));
                tgtYawDeg = facingSign * swimYawMag;

                // Streamline roll 8-arah ala Dave the Diver / Referensi #1:
                // Horizontal kanan: -68°, naik lurus: ~0°, menukik kanan-bawah: -115°..-138°
                float baseRoll = isSprinting ? sprintBaseRollDeg : swimBaseRollDeg;
                float movePitchDeg = Mathf.Atan2(vert, Mathf.Max(0.001f, horizAbs)) * Mathf.Rad2Deg;
                float clampedMovePitch = Mathf.Clamp(movePitchDeg, -68f, 82f);
                // facingSign = +1 (kanan) => roll = -baseRoll + clampedMovePitch; facingSign = -1 (kiri) => +baseRoll - clampedMovePitch
                tgtRollDeg = facingSign * (-baseRoll + clampedMovePitch);

                // Pitch 3D kedalaman: menukik memperlihatkan atas helm & tas (+pitch), mendongak memperlihatkan sisi dada (-pitch)
                tgtPitchDeg = -vert * verticalDepthPitchDeg;

                tgtLookX = safeMoveDir.x;
                tgtLookY = safeMoveDir.y;
            }
            else
            {
                // Idle melayang tenang 3/4 depan
                float gentleSway = Mathf.Sin(animClock * 0.65f) * 4.5f;
                tgtYawDeg = facingSign * idleYawDeg + gentleSway;
                tgtRollDeg = Mathf.Sin(animClock) * 2.4f;
                tgtPitchDeg = Mathf.Cos(animClock * 0.8f) * 3.5f;
                tgtLookX = facingSign * 0.35f;
                tgtLookY = Mathf.Sin(animClock * 0.7f) * 0.12f;
            }

            // 4. Exponential damping frame-rate independent (60/120/144 FPS mulus)
            float yawAlpha  = 1f - Mathf.Exp(-((isAiming || isReeling) ? aimTrackSpeed : yawTurnSpeed) * udt);
            float tiltAlpha = 1f - Mathf.Exp(-tiltBlendSpeed * udt);
            float poseAlpha = 1f - Mathf.Exp(-poseBlendSpeed * udt);

            curYawDeg       = Mathf.Lerp(curYawDeg, tgtYawDeg, yawAlpha);
            curRollDeg      = Mathf.DeltaAngle(0f, Mathf.LerpAngle(curRollDeg, tgtRollDeg, tiltAlpha));
            curPitchDeg     = Mathf.Lerp(curPitchDeg, tgtPitchDeg, tiltAlpha);
            curSwimBlend    = Mathf.Lerp(curSwimBlend, isSwimmingPose ? 1f : 0f, poseAlpha);
            curSprintBlend  = Mathf.Lerp(curSprintBlend, (isSwimmingPose && isSprinting) ? 1f : 0f, poseAlpha);
            curAimBlend     = Mathf.Lerp(curAimBlend, (isAiming || isFiringPose) ? 1f : 0f, 1f - Mathf.Exp(-aimTrackSpeed * udt));
            curReelBlend    = Mathf.Lerp(curReelBlend, isReeling ? 1f : 0f, 1f - Mathf.Exp(-aimTrackSpeed * udt));
            curHeadLookX    = Mathf.Lerp(curHeadLookX, tgtLookX, yawAlpha);
            curHeadLookY    = Mathf.Lerp(curHeadLookY, tgtLookY, yawAlpha);
            curSpineWaveAmp = Mathf.Lerp(curSpineWaveAmp, isSwimmingPose ? (isSprinting ? 1.5f : 1.0f) : 0.12f, poseAlpha);

            // 5. Update ekspresi wajah & auto-blink
            UpdateFaceExpression(udt, isSprinting && isSwimmingPose, isAiming || isFiringPose, isReeling, isReacting, reactionWasSuccess);

            // 6. Evaluasi & proyeksikan seluruh 17 slice 3D ke 2D + dynamic sorting
            bool useHarpoonGrip = harpoonVisible && harpoonPivot != null && (isAiming || isReeling || isFiringPose);
            EvaluateAndProjectAllParts(
                isReacting,
                reactionWasSuccess,
                useHarpoonGrip,
                harpoonPivot,
                safeAimDir);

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
        /// Menampilkan pose statis di Edit Mode untuk inspeksi visual cepat di Scene View.
        /// </summary>
        public void ApplyPreviewPose(PreviewPose pose)
        {
            if (!rigReady || rigRoot == null) return;

            fireImpulse = 0f;
            mashImpulse = 0f;
            reactionClock = 0.22f;

            switch (pose)
            {
                case PreviewPose.FrontZero:
                    curYawDeg = 0f; curRollDeg = 0f; curPitchDeg = 0f;
                    curSwimBlend = 0f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = 0f; curHeadLookY = 0f; curSpineWaveAmp = 0f; animClock = 0f;
                    SetFaceExpression(FaceExpression.Normal);
                    EvaluateAndProjectAllParts(false, false, false, null, Vector2.right);
                    break;

                case PreviewPose.IdleFront34:
                    curYawDeg = idleYawDeg; curRollDeg = 0f; curPitchDeg = 0f;
                    curSwimBlend = 0f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = 0.35f; curHeadLookY = 0f; curSpineWaveAmp = 0f; animClock = 0.4f;
                    SetFaceExpression(FaceExpression.Normal);
                    EvaluateAndProjectAllParts(false, false, false, null, Vector2.right);
                    break;

                case PreviewPose.SwimRight:
                    curYawDeg = swimYawDeg; curRollDeg = -swimBaseRollDeg; curPitchDeg = 0f;
                    curSwimBlend = 1f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = 1f; curHeadLookY = 0f; curSpineWaveAmp = 1f; animClock = 1.2f;
                    SetFaceExpression(FaceExpression.Normal);
                    EvaluateAndProjectAllParts(false, false, false, null, Vector2.right);
                    break;

                case PreviewPose.SwimLeft:
                    curYawDeg = -swimYawDeg; curRollDeg = swimBaseRollDeg; curPitchDeg = 0f;
                    curSwimBlend = 1f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = -1f; curHeadLookY = 0f; curSpineWaveAmp = 1f; animClock = 2.4f;
                    SetFaceExpression(FaceExpression.Normal);
                    EvaluateAndProjectAllParts(false, false, false, null, Vector2.left);
                    break;

                case PreviewPose.DiveDownRight:
                    curYawDeg = swimYawDeg * 0.85f; curRollDeg = -(swimBaseRollDeg + 42f); curPitchDeg = verticalDepthPitchDeg;
                    curSwimBlend = 1f; curSprintBlend = 1f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = 0.7f; curHeadLookY = -0.7f; curSpineWaveAmp = 1.3f; animClock = 1.6f;
                    SetFaceExpression(FaceExpression.Focus);
                    EvaluateAndProjectAllParts(false, false, false, null, new Vector2(0.7f, -0.7f));
                    break;

                case PreviewPose.ClimbUpRight:
                    curYawDeg = swimYawDeg * 0.75f; curRollDeg = -(swimBaseRollDeg - 52f); curPitchDeg = -verticalDepthPitchDeg * 0.8f;
                    curSwimBlend = 1f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = 0.6f; curHeadLookY = 0.8f; curSpineWaveAmp = 1.0f; animClock = 0.8f;
                    SetFaceExpression(FaceExpression.Normal);
                    EvaluateAndProjectAllParts(false, false, false, null, new Vector2(0.6f, 0.8f));
                    break;

                case PreviewPose.AimRight:
                    curYawDeg = aimYawDeg; curRollDeg = -3f; curPitchDeg = 0f;
                    curSwimBlend = 0f; curSprintBlend = 0f; curAimBlend = 1f; curReelBlend = 0f;
                    curHeadLookX = 1f; curHeadLookY = 0.1f; curSpineWaveAmp = 0f; animClock = 0.3f;
                    SetFaceExpression(FaceExpression.Focus);
                    EvaluateAndProjectAllParts(false, false, false, null, Vector2.right);
                    break;

                case PreviewPose.ReelStruggle:
                    curYawDeg = aimYawDeg - 6f; curRollDeg = 18f; curPitchDeg = -10f;
                    curSwimBlend = 0f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 1f;
                    curHeadLookX = 1f; curHeadLookY = 0.15f; curSpineWaveAmp = 0f; animClock = 1.1f;
                    SetFaceExpression(FaceExpression.Struggle);
                    EvaluateAndProjectAllParts(false, false, false, null, Vector2.right);
                    break;

                case PreviewPose.CatchSuccess:
                    curYawDeg = 8f; curRollDeg = 3f; curPitchDeg = -10f;
                    curSwimBlend = 0f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = 0f; curHeadLookY = 0.25f; curSpineWaveAmp = 0f; animClock = 0.5f;
                    SetFaceExpression(FaceExpression.Happy);
                    EvaluateAndProjectAllParts(true, true, false, null, Vector2.right);
                    break;

                case PreviewPose.CatchFail:
                    curYawDeg = 14f; curRollDeg = -6f; curPitchDeg = 12f;
                    curSwimBlend = 0f; curSprintBlend = 0f; curAimBlend = 0f; curReelBlend = 0f;
                    curHeadLookX = 0.2f; curHeadLookY = -0.3f; curSpineWaveAmp = 0f; animClock = 0.5f;
                    SetFaceExpression(FaceExpression.Shock);
                    EvaluateAndProjectAllParts(true, false, false, null, Vector2.right);
                    break;
            }
        }

        public void RemoveRigChildren()
        {
            Transform existing = transform.Find("LayeredRigRoot");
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

        // ─────────────────────── CORE 2.5D HAMBURGER PROJECTION ───────────────────────

        private void EvaluateAndProjectAllParts(
            bool isReacting,
            bool reactionWasSuccess,
            bool useHarpoonGrip,
            Transform harpoonPivot,
            Vector2 worldAimDir)
        {
            // Pastikan curRollDeg selalu ternormalisasi di [-180, +180] sebelum dikalikan rasio bagian tubuh
            float signedRollDeg = Mathf.DeltaAngle(0f, curRollDeg);

            // Quaternion orientasi tubuh 3D: RollZ (streamline) * PitchX (kedalaman naik/turun) * YawY (putaran kiri/kanan!)
            Quaternion bodyRot =
                Quaternion.Euler(0f, 0f, signedRollDeg) *
                Quaternion.Euler(curPitchDeg, 0f, 0f) *
                Quaternion.Euler(0f, curYawDeg, 0f);

            // Faktor foreshortening horizontal (kos-yaw) untuk stiker depan seperti ChestPack & Face
            float absCosYaw = Mathf.Abs(Mathf.Cos(curYawDeg * Mathf.Deg2Rad));
            float packScaleX = Mathf.Lerp(0.52f, 1.0f, absCosYaw);
            float faceScaleX = Mathf.Lerp(0.62f, 1.0f, absCosYaw);
            float glossScaleX = Mathf.Lerp(0.66f, 1.0f, absCosYaw);

            // Fase gelombang renang (mengalir dari dada -> perut -> pinggul -> paha -> boots!)
            float waveChest = Mathf.Sin(animClock) * curSpineWaveAmp;
            float waveMid   = Mathf.Sin(animClock - 0.65f) * curSpineWaveAmp;
            float waveHip   = Mathf.Sin(animClock - 1.25f) * curSpineWaveAmp;
            float kickSin   = Mathf.Sin(animClock - 1.6f);
            float kickCos   = Mathf.Cos(animClock - 1.6f);
            float armSin    = Mathf.Sin(animClock - 0.35f);
            float armCos    = Mathf.Cos(animClock - 0.35f);

            // Offset animasi reaksi tangkap
            float celebratePop = (isReacting && reactionWasSuccess)
                ? Mathf.Sin(Mathf.Clamp01(reactionClock / 0.48f) * Mathf.PI)
                : 0f;
            float failDroop = (isReacting && !reactionWasSuccess)
                ? Mathf.Clamp01((reactionClock / 0.48f - 0.2f) / 0.8f)
                : 0f;

            // ── A. TORSO 3-SLICE HAMBURGER + CHEST PACK + BACKPACK ──
            float recoilPushZ = -fireImpulse * 2.2f - mashImpulse * 1.4f;
            Vector3 pHipLocal   = new Vector3(0f, -7.4f + waveHip * 0.55f,   waveHip * 0.9f + recoilPushZ * 0.4f);
            Vector3 pMidLocal   = new Vector3(0f, -2.2f + waveMid * 0.40f,   0.3f + waveMid * 0.7f + recoilPushZ * 0.7f);
            Vector3 pChestLocal = new Vector3(0f,  3.0f + waveChest * 0.30f, 0.5f + waveChest * 0.5f + recoilPushZ);

            // Chest pack menonjol di depan dada (z+); Backpack menonjol di punggung (z-)
            Vector3 pPackLocal = pChestLocal + new Vector3(0f, -2.2f, 6.8f * depthPerspectiveScale);
            Vector3 pBackLocal = pMidLocal   + new Vector3(0f,  3.2f - failDroop * 0.8f, -8.4f * depthPerspectiveScale);

            SetProjectedPart(IdxTorsoHip,   bodyRot * (pHipLocal * Px),   signedRollDeg * 0.55f, Vector2.one, 0f);
            SetProjectedPart(IdxTorsoMid,   bodyRot * (pMidLocal * Px),   signedRollDeg * 0.70f, Vector2.one, 0.005f);
            SetProjectedPart(IdxTorsoChest, bodyRot * (pChestLocal * Px), signedRollDeg * 0.82f, Vector2.one, 0.010f);
            SetProjectedPart(IdxChestPack,  bodyRot * (pPackLocal * Px),  signedRollDeg * 0.85f, new Vector2(packScaleX, 1f), 0.018f);
            SetProjectedPart(IdxBackpack,   bodyRot * (pBackLocal * Px),  signedRollDeg * 0.92f, Vector2.one, -0.025f);

            // ── B. KAKI (2 SEGMEN PER KAKI: PAHA + BOOTS COKLAT ORANYE) ──
            float kickAmp = Mathf.Lerp(1.6f, Mathf.Lerp(5.8f, 8.2f, curSprintBlend), curSwimBlend);
            float legSpreadX = Mathf.Lerp(4.6f, 4.0f, curSwimBlend) + celebratePop * 1.4f;
            float kneeBend = Mathf.Lerp(0.6f, 2.2f, curSwimBlend);

            // Kaki kiri (-X lokal) & kaki kanan (+X lokal) mengayuh bergantian sepanjang Z lokal!
            float lKickZ = kickSin * kickAmp + curReelBlend * 2.5f;
            float rKickZ = -kickSin * kickAmp + curReelBlend * 4.0f;
            float lKickY = -Mathf.Abs(kickSin) * (curSwimBlend * 1.1f) + celebratePop * 2.2f;
            float rKickY = -Mathf.Abs(kickSin) * (curSwimBlend * 1.1f) + celebratePop * 2.2f;

            Vector3 lThighLocal = new Vector3(-legSpreadX, -12.0f + lKickY * 0.5f, lKickZ * 0.45f - kneeBend * curSwimBlend * 0.25f);
            Vector3 lBootLocal  = new Vector3(-legSpreadX - 0.3f, -18.2f + lKickY, lKickZ + kickCos * curSwimBlend * 1.6f);

            Vector3 rThighLocal = new Vector3( legSpreadX, -12.0f + rKickY * 0.5f, rKickZ * 0.45f - kneeBend * curSwimBlend * 0.25f);
            Vector3 rBootLocal  = new Vector3( legSpreadX + 0.3f, -18.2f + rKickY, rKickZ - kickCos * curSwimBlend * 1.6f);

            float lBootRot = signedRollDeg + kickSin * curSwimBlend * 20f - celebratePop * 16f;
            float rBootRot = signedRollDeg - kickSin * curSwimBlend * 20f + celebratePop * 16f;

            SetProjectedPart(IdxLeftThigh,  bodyRot * (lThighLocal * Px), signedRollDeg * 0.7f, Vector2.one, 0f);
            SetProjectedPart(IdxLeftBoot,   bodyRot * (lBootLocal * Px),  lBootRot, Vector2.one, 0.004f);
            SetProjectedPart(IdxRightThigh, bodyRot * (rThighLocal * Px), signedRollDeg * 0.7f, Vector2.one, 0f);
            SetProjectedPart(IdxRightBoot,  bodyRot * (rBootLocal * Px),  rBootRot, Vector2.one, 0.004f);

            // ── C. LENGAN (2 SEGMEN PER LENGAN + 2-HAND HARPOON GRIP!) ──
            Vector3 lShoulderLocal = new Vector3(-9.3f, 2.8f, 0.2f);
            Vector3 rShoulderLocal = new Vector3( 9.3f, 2.8f, 0.2f);

            Vector3 lShoulderProj = bodyRot * (lShoulderLocal * Px);
            Vector3 rShoulderProj = bodyRot * (rShoulderLocal * Px);

            hasTwoHandGripActive = false;

            if (useHarpoonGrip && harpoonPivot != null)
            {
                // Konversi posisi gagang & laras depan HarpoonGun ke ruang lokal rigRoot!
                Vector2 aimN = worldAimDir.sqrMagnitude > 0.001f ? worldAimDir.normalized : Vector2.right;
                bool pointingLeft = aimN.x < 0f;
                // Vektor "bawah" relatif terhadap gagang senjata (memperhitungkan flipY saat membidik ke kiri)
                Vector2 gunDown = pointingLeft
                    ? new Vector2(-aimN.y, aimN.x)
                    : new Vector2(aimN.y, -aimN.x);

                Vector3 pivotWorld = harpoonPivot.position;
                Vector3 handleWorld   = pivotWorld + (Vector3)(aimN * harpoonHandleOffset   + gunDown * harpoonGripDownOffset);
                Vector3 foregripWorld = pivotWorld + (Vector3)(aimN * harpoonForegripOffset + gunDown * (harpoonGripDownOffset * 0.8f));

                Vector3 handleLocalRig   = rigRoot.InverseTransformPoint(handleWorld);
                Vector3 foregripLocalRig = rigRoot.InverseTransformPoint(foregripWorld);

                // Tentukan bahu mana yang lebih dekat kamera (near = pegang gagang depan senjata; far = menyangga laras di belakang senjata)
                bool leftIsNear = lShoulderProj.z >= rShoulderProj.z;

                // Kedalaman Z: nearHand di DEPAN senjata, farHand di BELAKANG senjata (tapi tetap di depan dada)
                float chestFrontZ = Mathf.Max(partDepthZ[IdxChestPack], partDepthZ[IdxTorsoChest]);
                float farHandZ  = chestFrontZ + 0.09f;
                float nearHandZ = chestFrontZ + 0.22f;

                Vector3 nearHandPos = new Vector3(handleLocalRig.x,   handleLocalRig.y,   nearHandZ);
                Vector3 farHandPos  = new Vector3(foregripLocalRig.x, foregripLocalRig.y, farHandZ);

                if (leftIsNear)
                {
                    Vector3 lElbow = Vector3.Lerp(lShoulderProj, nearHandPos, 0.48f) + new Vector3(0f, -0.05f, 0.04f);
                    Vector3 rElbow = Vector3.Lerp(rShoulderProj, farHandPos,  0.48f) + new Vector3(0f, -0.04f, -0.02f);
                    SetProjectedPart(IdxLeftArmUp,  lElbow,      0f, Vector2.one, 0f);
                    SetProjectedPart(IdxLeftHand,   nearHandPos, 0f, Vector2.one, 0.02f);
                    SetProjectedPart(IdxRightArmUp, rElbow,      0f, Vector2.one, 0f);
                    SetProjectedPart(IdxRightHand,  farHandPos,  0f, Vector2.one, 0f);
                }
                else
                {
                    Vector3 rElbow = Vector3.Lerp(rShoulderProj, nearHandPos, 0.48f) + new Vector3(0f, -0.05f, 0.04f);
                    Vector3 lElbow = Vector3.Lerp(lShoulderProj, farHandPos,  0.48f) + new Vector3(0f, -0.04f, -0.02f);
                    SetProjectedPart(IdxRightArmUp, rElbow,      0f, Vector2.one, 0f);
                    SetProjectedPart(IdxRightHand,  nearHandPos, 0f, Vector2.one, 0.02f);
                    SetProjectedPart(IdxLeftArmUp,  lElbow,      0f, Vector2.one, 0f);
                    SetProjectedPart(IdxLeftHand,   farHandPos,  0f, Vector2.one, 0f);
                }

                hasTwoHandGripActive = true;
            }
            else
            {
                // Gerak lengan organik (Idle mengapung, Swim mengayuh, Celebrate angkat tangan tinggi, Fail lemas)
                float armStroke = Mathf.Lerp(1.6f, Mathf.Lerp(5.0f, 7.2f, curSprintBlend), curSwimBlend);
                float swimTuckY = -curSwimBlend * 2.5f;

                Vector3 lUpLocal, lHandLocal, rUpLocal, rHandLocal;

                if (celebratePop > 0.01f)
                {
                    lUpLocal   = Vector3.Lerp(lShoulderLocal, new Vector3(-11.0f,  9.5f,  2.5f), celebratePop);
                    lHandLocal = Vector3.Lerp(new Vector3(-10.5f, -2.5f, 1.0f), new Vector3(-13.5f, 16.5f, 4.5f), celebratePop);
                    rUpLocal   = Vector3.Lerp(rShoulderLocal, new Vector3( 11.0f,  9.5f,  2.5f), celebratePop);
                    rHandLocal = Vector3.Lerp(new Vector3( 10.5f, -2.5f, 1.0f), new Vector3( 13.5f, 16.5f, 4.5f), celebratePop);
                }
                else
                {
                    float droopY = -failDroop * 3.2f;
                    lUpLocal   = lShoulderLocal + new Vector3(-0.4f, swimTuckY * 0.4f + droopY * 0.5f + armSin * 0.9f,  armCos * armStroke * 0.45f);
                    lHandLocal = lShoulderLocal + new Vector3(-1.4f, -5.2f + swimTuckY + droopY + armSin * 1.8f,        armCos * armStroke + 1.0f);

                    rUpLocal   = rShoulderLocal + new Vector3( 0.4f, swimTuckY * 0.4f + droopY * 0.5f - armSin * 0.9f, -armCos * armStroke * 0.45f);
                    rHandLocal = rShoulderLocal + new Vector3( 1.4f, -5.2f + swimTuckY + droopY - armSin * 1.8f,       -armCos * armStroke + 1.0f);
                }

                SetProjectedPart(IdxLeftArmUp,  bodyRot * (lUpLocal * Px),   signedRollDeg * 0.4f, Vector2.one, 0f);
                SetProjectedPart(IdxLeftHand,   bodyRot * (lHandLocal * Px), signedRollDeg * 0.4f, Vector2.one, 0.005f);
                SetProjectedPart(IdxRightArmUp, bodyRot * (rUpLocal * Px),   signedRollDeg * 0.4f, Vector2.one, 0f);
                SetProjectedPart(IdxRightHand,  bodyRot * (rHandLocal * Px), signedRollDeg * 0.4f, Vector2.one, 0.005f);
            }

            // ── D. KEPALA 4-LAYER SPHERICAL PARALLAX (HELM DOME, HEAD WINDOW, FACE, GLASS GLOSS) ──
            // Pusat bola helm berada di puncak leher torso
            Vector3 neckAnchorLocal = new Vector3(0f, 16.2f - curSwimBlend * 1.0f - failDroop * 1.4f, curSwimBlend * 2.0f + recoilPushZ * 0.8f);
            Vector3 helmetCenterProj = bodyRot * (neckAnchorLocal * Px);

            // Saat berenang (termasuk menukik tajam), kepala tetap terjaga dalam ±28° agar wajah selalu manis & terbaca!
            float headCounterRoll = Mathf.Clamp(signedRollDeg * Mathf.Lerp(0.32f, 0.22f, curSwimBlend), -28f, 28f);
            // Arah hadap wajah di permukaan bola helm (gabungan yaw tubuh + lirikan aktif ke gerak/kursor)
            float yawRad = curYawDeg * Mathf.Deg2Rad;
            float gazeX = Mathf.Sin(yawRad) * 0.72f + curHeadLookX * 0.28f;
            float gazeY = curHeadLookY * 0.34f - curPitchDeg * 0.012f + curSwimBlend * 0.10f - failDroop * 0.22f;

            Vector2 gazeDir2D = new Vector2(gazeX, gazeY);
            float gazeMag = gazeDir2D.magnitude;
            if (gazeMag > 0.78f)
            {
                gazeDir2D *= (0.78f / gazeMag);
            }
            float gazeZ = Mathf.Sqrt(Mathf.Max(0.25f, 1f - gazeDir2D.sqrMagnitude));

            // Proyeksikan 3 layer depan di permukaan hemisphere bola helm (radius bertingkat untuk paralaks nyata!)
            float rWinPx   = 6.4f * depthPerspectiveScale;
            float rFacePx  = 7.7f * depthPerspectiveScale;
            float rGlossPx = 8.4f * depthPerspectiveScale;

            Vector3 winOffset   = new Vector3(gazeDir2D.x * rWinPx,   (gazeDir2D.y * 5.2f - 1.2f), gazeZ * rWinPx) * Px;
            Vector3 faceOffset  = new Vector3(gazeDir2D.x * rFacePx,  (gazeDir2D.y * 5.8f - 2.2f), gazeZ * rFacePx) * Px;
            Vector3 glossOffset = new Vector3(gazeDir2D.x * rGlossPx, (gazeDir2D.y * 4.8f - 0.4f), gazeZ * rGlossPx) * Px;

            // Rotasi lembut wajah mengikuti counter-roll kepala
            Quaternion headRollQ = Quaternion.Euler(0f, 0f, headCounterRoll);
            Vector3 winProj   = helmetCenterProj + headRollQ * winOffset;
            Vector3 faceProj  = helmetCenterProj + headRollQ * faceOffset;
            Vector3 glossProj = helmetCenterProj + headRollQ * glossOffset;

            // Pastikan urutan 4 layer helm selalu konsisten (Dome < Window < Face < Gloss) tanpa Z-fighting
            float helmetBaseZ = helmetCenterProj.z + 0.08f;
            SetProjectedPart(IdxHelmetDome,  helmetCenterProj, headCounterRoll * 0.5f, Vector2.one, 0.08f);
            SetProjectedPartWithForcedDepth(IdxHeadWindow,  winProj,   headCounterRoll, new Vector2(faceScaleX, 1f),  helmetBaseZ + 0.05f);
            SetProjectedPartWithForcedDepth(IdxFace,        faceProj,  headCounterRoll, new Vector2(faceScaleX, 1f),  helmetBaseZ + 0.08f);
            SetProjectedPartWithForcedDepth(IdxHelmetGloss, glossProj, headCounterRoll, new Vector2(glossScaleX, 1f), helmetBaseZ + 0.11f);

            // ── E. DYNAMIC DEPTH SORTING (ZERO-GC INSERTION SORT) ──
            ApplyDynamicSortingOrders();
        }

        private void SetProjectedPart(int idx, Vector3 pos3D, float rotZ, Vector2 scale2D, float depthBias)
        {
            Transform tr = partTransforms[idx];
            if (tr == null) return;

            tr.localPosition = new Vector3(pos3D.x, pos3D.y, 0f);
            tr.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            tr.localScale = new Vector3(scale2D.x, scale2D.y, 1f);
            partDepthZ[idx] = pos3D.z + depthBias;
        }

        private void SetProjectedPartWithForcedDepth(int idx, Vector3 pos3D, float rotZ, Vector2 scale2D, float forcedDepthZ)
        {
            Transform tr = partTransforms[idx];
            if (tr == null) return;

            tr.localPosition = new Vector3(pos3D.x, pos3D.y, 0f);
            tr.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            tr.localScale = new Vector3(scale2D.x, scale2D.y, 1f);
            partDepthZ[idx] = forcedDepthZ;
        }

        private void ApplyDynamicSortingOrders()
        {
            // Insertion sort 17 elemen berdasarkan partDepthZ (ascending: belakang -> depan), zero GC!
            for (int i = 0; i < PartCount; i++)
            {
                sortOrderIndices[i] = i;
            }

            for (int i = 1; i < PartCount; i++)
            {
                int keyIdx = sortOrderIndices[i];
                float keyDepth = partDepthZ[keyIdx];
                int j = i - 1;
                while (j >= 0 && partDepthZ[sortOrderIndices[j]] > keyDepth)
                {
                    sortOrderIndices[j + 1] = sortOrderIndices[j];
                    j--;
                }
                sortOrderIndices[j + 1] = keyIdx;
            }

            int baseOrder = templateRenderer != null ? templateRenderer.sortingOrder : 0;
            // Pakai stride 2 (-16, -14, ..., +16) agar HarpoonGun bisa menyisip persis di antara tangan belakang & depan!
            int leftHandOrder = baseOrder;
            int rightHandOrder = baseOrder;

            for (int rank = 0; rank < PartCount; rank++)
            {
                int partIdx = sortOrderIndices[rank];
                int order = baseOrder + (rank - 8) * 2;
                SpriteRenderer sr = partRenderers[partIdx];
                if (sr != null)
                {
                    sr.sortingOrder = order;
                }

                if (partIdx == IdxLeftHand) leftHandOrder = order;
                else if (partIdx == IdxRightHand) rightHandOrder = order;
            }

            if (hasTwoHandGripActive)
            {
                int nearHandOrder = Mathf.Max(leftHandOrder, rightHandOrder);
                // Sisipkan senjata tepat 1 tingkat di bawah tangan terdepan (sehingga tangan depan di atas senjata, tangan belakang di bawah senjata!)
                recommendedHarpoonSortingOffset = (nearHandOrder - 1) - baseOrder;
            }
            else
            {
                recommendedHarpoonSortingOffset = 18;
            }
        }

        // ─────────────────────── EKSPRESI WAJAH & AUTO-BLINK ───────────────────────

        private void UpdateFaceExpression(
            float udt,
            bool isSprinting,
            bool isAiming,
            bool isReeling,
            bool isReacting,
            bool reactionWasSuccess)
        {
            FaceExpression target;
            if (isReacting)
            {
                target = reactionWasSuccess ? FaceExpression.Happy : FaceExpression.Shock;
                blinkTimer = 0f;
            }
            else if (isReeling)
            {
                target = FaceExpression.Struggle;
                blinkTimer = 0f;
            }
            else if (isAiming || isSprinting)
            {
                target = FaceExpression.Focus;
                blinkTimer = 0f;
            }
            else
            {
                // Auto-blink periodik saat Normal / Idle / Swim santai
                if (blinkTimer > 0f)
                {
                    blinkTimer -= udt;
                    target = FaceExpression.Blink;
                }
                else
                {
                    blinkCooldown -= udt;
                    if (blinkCooldown <= 0f)
                    {
                        blinkTimer = blinkDuration;
                        blinkCooldown = Random.Range(minBlinkInterval, maxBlinkInterval);
                        target = FaceExpression.Blink;
                    }
                    else
                    {
                        target = FaceExpression.Normal;
                    }
                }
            }

            SetFaceExpression(target);
        }

        public void SetFaceExpression(FaceExpression expr)
        {
            if (currentExpression == expr && partRenderers[IdxFace] != null && partRenderers[IdxFace].sprite != null)
            {
                return;
            }

            currentExpression = expr;
            SpriteRenderer faceSr = partRenderers[IdxFace];
            if (faceSr == null) return;

            Sprite sp = expr switch
            {
                FaceExpression.Blink    => faceBlinkSprite    ?? faceNormalSprite,
                FaceExpression.Focus    => faceFocusSprite    ?? faceNormalSprite,
                FaceExpression.Struggle => faceStruggleSprite ?? faceNormalSprite,
                FaceExpression.Happy    => faceHappySprite    ?? faceNormalSprite,
                FaceExpression.Shock    => faceShockSprite    ?? faceNormalSprite,
                _                       => faceNormalSprite
            };

            if (sp != null)
            {
                faceSr.sprite = sp;
            }
        }

        // ─────────────────────── INTERNAL SETUP & HELPERS ───────────────────────

        private void LoadDefaultSpritesIfMissing()
        {
            if (helmetDomeSprite == null)   helmetDomeSprite   = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_helmet_dome");
            if (headWindowSprite == null)   headWindowSprite   = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_head_window");
            if (helmetGlossSprite == null)  helmetGlossSprite  = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_helmet_gloss");
            if (faceNormalSprite == null)   faceNormalSprite   = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_face_normal");
            if (faceBlinkSprite == null)    faceBlinkSprite    = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_face_blink");
            if (faceFocusSprite == null)    faceFocusSprite    = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_face_focus");
            if (faceStruggleSprite == null) faceStruggleSprite = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_face_struggle");
            if (faceHappySprite == null)    faceHappySprite    = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_face_happy");
            if (faceShockSprite == null)    faceShockSprite    = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_face_shock");
            if (torsoChestSprite == null)   torsoChestSprite   = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_torso_chest");
            if (torsoMidSprite == null)     torsoMidSprite     = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_torso_mid");
            if (torsoHipSprite == null)     torsoHipSprite     = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_torso_hip");
            if (chestPackSprite == null)    chestPackSprite    = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_chest_pack");
            if (backpackSprite == null)     backpackSprite     = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_backpack");
            if (armUpperSprite == null)     armUpperSprite     = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_arm_upper");
            if (handSprite == null)         handSprite         = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_hand");
            if (thighSprite == null)        thighSprite        = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_thigh");
            if (bootSprite == null)         bootSprite         = Resources.Load<Sprite>($"{ResourcesFolder}/acep_layer_boot");
        }

        private void BuildOrReuseHierarchy()
        {
            Transform existing = transform.Find("LayeredRigRoot");
            if (existing != null)
            {
                if (Application.isPlaying) Destroy(existing.gameObject);
                else DestroyImmediate(existing.gameObject);
            }

            // Pastikan preview rig lama tidak ikut menumpuk jika ada
            Transform legacyRoot = transform.Find("ModularRigRoot");
            if (legacyRoot != null)
            {
                if (Application.isPlaying) Destroy(legacyRoot.gameObject);
                else DestroyImmediate(legacyRoot.gameObject);
            }

            GameObject rootObj = new GameObject("LayeredRigRoot");
            rigRoot = rootObj.transform;
            rigRoot.SetParent(transform, false);
            rigRoot.localPosition = Vector3.zero;
            rigRoot.localRotation = Quaternion.identity;
            rigRoot.localScale = Vector3.one;

            Sprite[] partSprites =
            {
                backpackSprite, torsoHipSprite, torsoMidSprite, torsoChestSprite, chestPackSprite,
                thighSprite, bootSprite, thighSprite, bootSprite,
                armUpperSprite, handSprite, armUpperSprite, handSprite,
                helmetDomeSprite, headWindowSprite, faceNormalSprite, helmetGlossSprite
            };

            for (int i = 0; i < PartCount; i++)
            {
                GameObject go = new GameObject(PartNames[i]);
                Transform tr = go.transform;
                tr.SetParent(rigRoot, false);
                tr.localPosition = Vector3.zero;
                tr.localRotation = Quaternion.identity;
                tr.localScale = Vector3.one;

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = partSprites[i];

                partTransforms[i] = tr;
                partRenderers[i] = sr;
            }
        }

        private void SyncMaterialAndBaseSorting()
        {
            Material mat = templateRenderer != null ? templateRenderer.sharedMaterial : null;
            int layerId = templateRenderer != null ? templateRenderer.sortingLayerID : SortingLayer.NameToID("Entities");
            Color tint = templateRenderer != null ? templateRenderer.color : Color.white;

            for (int i = 0; i < PartCount; i++)
            {
                SpriteRenderer sr = partRenderers[i];
                if (sr == null) continue;
                if (mat != null) sr.sharedMaterial = mat;
                sr.sortingLayerID = layerId;
                sr.color = tint;
            }
        }

        private void SyncColorFromTemplate()
        {
            if (templateRenderer == null) return;
            Color tint = templateRenderer.color;
            for (int i = 0; i < PartCount; i++)
            {
                SpriteRenderer sr = partRenderers[i];
                if (sr != null && sr.color != tint)
                {
                    sr.color = tint;
                }
            }
        }

        private void SpawnCelebrationSparkles()
        {
            GameObject fxObj = new GameObject("AcepCatchSparkles");
            fxObj.transform.position = transform.position + new Vector3(0f, 0.55f, 0f);

            ParticleSystem ps = fxObj.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // AddComponent langsung memutar; stop dulu agar duration boleh diubah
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
            renderer.sortingOrder = 22;
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
            renderer.material = new Material(shader);

            ps.Play();
            Destroy(fxObj, 1f);
        }
    }
}
