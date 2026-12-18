using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Controller animasi menyelam karakter Acep ala Dave the Diver.
    /// Menggabungkan Sprite Sheet Animator (Idle, Swim, Sprint, Aim, Fire, Reel, CatchSuccess, CatchFail)
    /// dengan gerak prosedural halus (rotasi badan 8-arah, bobbing bawah air, squash-stretch,
    /// HarpoonPivot 360 derajat + recoil, serta gelembung pixel-art multi-state).
    ///
    /// Catatan Hirarki:
    /// - Script ini dipasang di Root Player (bersama PlayerMovement, Rigidbody2D, Collider2D, HarpoonSystem).
    /// - Visual karakter (SpriteRenderer + Animator) berada di child "VisualRoot" agar rotasi/bobbing
    ///   tidak mengganggu Collider2D atau fisika.
    /// </summary>
    public class PlayerDiveAnimator : MonoBehaviour
    {
        public enum DiveRigMode
        {
            LayeredHamburger25D,
            LegacyFlatModular,
            SpriteSheet
        }

        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Referensi Komponen")]
        [SerializeField] private PlayerMovement playerMovement;
        [SerializeField] private HarpoonSystem harpoonSystem;
        [SerializeField] private CharacterSquashStretch squashStretch;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Animator animator;
        [SerializeField] private SpriteRenderer bodySpriteRenderer;

        [Header("Mode Rig Karakter (Default: Layered 2.5D Hamburger)")]
        [Tooltip("Pilih sistem animasi: LayeredHamburger25D (17-part 2.5D baru), LegacyFlatModular (7-part lama), atau SpriteSheet")]
        [SerializeField] private DiveRigMode rigMode = DiveRigMode.LayeredHamburger25D;
        [SerializeField] private AcepLayeredRigAnimator layeredRig;
        [SerializeField] private AcepModularRigAnimator modularRig;
        [HideInInspector, SerializeField] private bool useModularRig = true;

        [Header("Senjata Harpoon (Child Pivot 360°)")]
        [SerializeField] private Transform harpoonPivot;
        [SerializeField] private SpriteRenderer harpoonGunRenderer;
        [SerializeField] private Transform firePoint;

        [Tooltip("Offset bahu/tangan untuk pangkal HarpoonPivot saat menghadap kanan")]
        [SerializeField] private Vector2 harpoonShoulderOffset = new Vector2(0.14f, -0.04f);

        [Tooltip("Jarak mundur recoil harpoon saat menembak")]
        [SerializeField] private float harpoonRecoilDistance = 0.24f;

        [Tooltip("Kecepatan pemulihan recoil harpoon")]
        [SerializeField] private float harpoonRecoilRecoverSpeed = 12f;

        [Tooltip("Durasi tampilan pose recoil setelah menembak")]
        [SerializeField] private float firePoseDuration = 0.24f;

        [Header("Orientasi & Rotasi Renang (Dave the Diver Feel)")]
        [Tooltip("Sudut maksimal badan mendongak saat berenang naik lurus (derajat)")]
        [SerializeField, Range(30f, 89f)] private float maxClimbPitch = 80f;

        [Tooltip("Sudut maksimal badan menukik saat berenang turun lurus (derajat)")]
        [SerializeField, Range(30f, 89f)] private float maxDivePitch = 80f;

        [Tooltip("Kecepatan interpolasi rotasi badan saat berbelok/naik/turun")]
        [SerializeField] private float tiltSmoothSpeed = 12f;

        [Tooltip("Kecepatan interpolasi rotasi badan kembali tegak saat berhenti/aim")]
        [SerializeField] private float uprightReturnSpeed = 14f;

        [Tooltip("Mode SpriteSheet: izinkan sprite dimiringkan mengikuti arah renang. Default mati, karena memutar pixel art membuat pixel bergerigi; badan cukup di-flip kiri/kanan.")]
        [SerializeField] private bool allowSpriteTilt = false;

        [Header("SpriteSheet: Putar Halus")]
        [Tooltip("Sudut miring maksimal sprite saat berenang serong/atas/bawah (derajat)")]
        [SerializeField, Range(0f, 89f)] private float spriteMaxPitch = 50f;

        [Tooltip("Kecepatan sprite menyusul sudut renang")]
        [SerializeField] private float spritePitchSmoothSpeed = 10f;

        [Tooltip("Durasi transisi pose tegak (idle) <-> pose renang: badan diputar bertahap sebelum ganti sprite")]
        [SerializeField] private float poseBlendDuration = 0.15f;

        [Tooltip("Balik arah instan (mirror langsung, tanpa lengkungan/menipis). Kemiringan naik-turun tetap dipakai. " +
                 "Matikan untuk kembali ke animasi balik arah lengkung lama.")]
        [SerializeField] private bool instantTurn = true;

        [Tooltip("Durasi balik arah saat berenang: badan melengkung lewat atas (atau lewat bawah saat menukik) sampai tegak, lalu turun ke arah baru")]
        [SerializeField] private float arcTurnDuration = 0.3f;

        [Tooltip("Ketebalan badan paling tipis di puncak lengkungan (1 = tidak menipis)")]
        [SerializeField, Range(0.1f, 1f)] private float arcTurnMinThickness = 0.5f;

        [Tooltip("Lebar sudut di sekitar posisi tegak tempat badan mulai menipis (derajat)")]
        [SerializeField, Range(5f, 90f)] private float arcTurnThinAngle = 45f;

        [Tooltip("Durasi balik arah saat diam (idle): menipis, dicerminkan, melebar")]
        [SerializeField] private float idleTurnDuration = 0.2f;

        [Tooltip("Durasi balik arah saat membidik / reel / menembak (dibuat cepat agar bidikan responsif)")]
        [SerializeField] private float aimTurnDuration = 0.1f;

        [Tooltip("Lebar sprite paling sempit saat balik arah dalam pose tegak")]
        [SerializeField, Range(0.1f, 1f)] private float uprightTurnMinWidth = 0.4f;

        [Tooltip("Badan sedikit naik saat balik arah dalam pose tegak (unit dunia)")]
        [SerializeField] private float uprightTurnHop = 0.06f;

        [Header("Bobbing Air")]
        [SerializeField] private float idleBobAmplitude = 0.065f;
        [SerializeField] private float idleBobFrequency = 2.3f;
        [SerializeField] private float swimWaveAmplitude = 0.035f;
        [SerializeField] private float swimWaveFrequency = 7.5f;

        [Header("Pulse & Squash-Stretch (Sweet-Spot Indie)")]
        [SerializeField] private float idlePulseAmplitude = 0.035f;
        [SerializeField] private float idlePulseFrequency = 1.15f;
        [SerializeField] private float swimPulseAmplitude = 0.048f;
        [SerializeField] private float swimPulseFrequency = 3.0f;
        [SerializeField] private float sprintPulseAmplitude = 0.060f;
        [SerializeField] private float sprintPulseFrequency = 4.6f;
        [SerializeField] private float aimPulseAmplitude = 0.030f;
        [SerializeField] private float aimPulseFrequency = 1.4f;
        [SerializeField] private float reelPulseAmplitude = 0.055f;
        [SerializeField] private float reelPulseFrequency = 5.4f;

        [Space(4)]
        [SerializeField] private float startSwimStretch = 0.14f;
        [SerializeField] private float stopSwimSquash = 0.12f;
        [SerializeField] private float sprintBurstStretch = 0.19f;
        [SerializeField] private float turnAroundSquash = 0.15f;
        [SerializeField] private float aimEnterSquash = 0.13f;
        [SerializeField] private float fireRecoilSquash = 0.20f;
        [SerializeField] private float mashTugSquash = 0.15f;
        [SerializeField] private float catchSuccessPop = 0.22f;
        [SerializeField] private float catchFailSquash = 0.18f;

        [Header("Reel / Struggle & Reaksi Tangkap")]
        [SerializeField] private float reelShakeAmplitude = 0.035f;
        [SerializeField] private float reelShakeFrequency = 26f;
        [SerializeField] private float mashTugDistance = 0.14f;
        [SerializeField] private float catchReactionDuration = 0.48f;

        [Header("Gelembung Pixel Art (Multi-State)")]
        [Tooltip("ParticleSystem gelembung (biasanya VFX_AcepBubbles memakai Mat_PxBubble)")]
        [SerializeField] private ParticleSystem bubbleParticles;
        [SerializeField] private float idleBubbleRate = 2.2f;
        [SerializeField] private float swimBubbleRate = 7.5f;
        [SerializeField] private float sprintBubbleRate = 26f;
        [SerializeField] private float reelBubbleRate = 14f;
        [SerializeField] private int fireBurstBubbleCount = 10;

        // ─────────────────────── ANIMATOR HASHES ────────────────────────
        private static readonly int HashSpeed        = Animator.StringToHash("Speed");
        private static readonly int HashIsMoving     = Animator.StringToHash("IsMoving");
        private static readonly int HashIsSprinting  = Animator.StringToHash("IsSprinting");
        private static readonly int HashIsAiming     = Animator.StringToHash("IsAiming");
        private static readonly int HashIsReeling    = Animator.StringToHash("IsReeling");
        private static readonly int HashFire         = Animator.StringToHash("Fire");
        private static readonly int HashCatchSuccess = Animator.StringToHash("CatchSuccess");
        private static readonly int HashCatchFail    = Animator.StringToHash("CatchFail");

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private bool facingRight = true;
        private Vector2 lastSwimDir = Vector2.right;
        private Vector2 lastAimDir = Vector2.right;
        private float currentBodyAngleZ;
        private Vector3 visualBaseLocalPos;
        private Vector3 visualBaseLocalScale = Vector3.one;

        private float firePoseTimer;
        private float harpoonRecoilAmount;
        private Vector2 bodyRecoilOffset;
        private float reactionTimer;
        private bool reactionWasSuccess;
        private bool wasMoving;
        private bool wasSprinting;
        private bool wasAiming;
        private float bobClock;

        private FishingGaugeUI boundGauge;

        // SpriteSheet: putar halus
        private float swimPoseBlend;        // 0 = pose tegak, 1 = siap pakai sprite renang
        private bool spriteSwimPoseShown;   // Animator sedang menampilkan sprite renang
        private float spritePitch;          // sudut renang yang dihaluskan (derajat, + = naik)
        private float turnTimer;            // sisa waktu animasi balik arah
        private float turnTotal = 0.01f;    // durasi balik arah yang sedang berjalan
        private bool turnIsArc;             // true = lengkungan renang, false = menipis-melebar (pose tegak)
        private float arcStartHeading;      // arah badan di awal lengkungan (derajat, 0 = kanan, 90 = atas)
        private float arcTargetWrap;        // kelipatan 360 agar lengkungan lewat atas / bawah
        private bool arcViaBottom;          // lengkungan lewat bawah (saat menukik)
        private float arcHeading;           // arah badan saat ini selama lengkungan
        private bool turnFacingInit;
        private bool turnLastFacingRight;

        private bool IsSpriteSheetMode => rigMode == DiveRigMode.SpriteSheet;
        private bool IsTurning => IsSpriteSheetMode && turnTimer > 0f;
        private bool IsArcTurning => IsTurning && turnIsArc;
        private float TurnProgress => turnTimer > 0f ? 1f - turnTimer / turnTotal : 1f;

        private bool IsLayeredRigActive => rigMode == DiveRigMode.LayeredHamburger25D && layeredRig != null && layeredRig.IsRigReady;
        private bool IsLegacyModularRigActive => rigMode == DiveRigMode.LegacyFlatModular && modularRig != null && modularRig.IsRigReady;

        // ─────────────────────── LIFECYCLE ──────────────────────────────
        private void Awake()
        {
            ResolveReferences();

            if (visualRoot != null)
            {
                visualBaseLocalPos = visualRoot.localPosition;
                visualBaseLocalScale = new Vector3(
                    Mathf.Abs(visualRoot.localScale.x) > 0.001f ? Mathf.Abs(visualRoot.localScale.x) : 1f,
                    Mathf.Abs(visualRoot.localScale.y) > 0.001f ? Mathf.Abs(visualRoot.localScale.y) : 1f,
                    1f
                );
            }

            if (rigMode == DiveRigMode.LayeredHamburger25D && visualRoot != null)
            {
                if (layeredRig == null)
                {
                    layeredRig = visualRoot.GetComponent<AcepLayeredRigAnimator>();
                    if (layeredRig == null)
                    {
                        layeredRig = visualRoot.gameObject.AddComponent<AcepLayeredRigAnimator>();
                    }
                }

                if (layeredRig.InitializeRig(bodySpriteRenderer, true) && animator != null)
                {
                    animator.enabled = false;
                }
            }
            else if (rigMode == DiveRigMode.LegacyFlatModular && useModularRig && visualRoot != null)
            {
                if (modularRig == null)
                {
                    modularRig = visualRoot.GetComponent<AcepModularRigAnimator>();
                    if (modularRig == null)
                    {
                        modularRig = visualRoot.gameObject.AddComponent<AcepModularRigAnimator>();
                    }
                }

                if (modularRig.InitializeRig(bodySpriteRenderer, true) && animator != null)
                {
                    animator.enabled = false;
                }
            }
            else if (rigMode == DiveRigMode.SpriteSheet)
            {
                // Mode frame-by-frame: sembunyikan rig layered/modular, tampilkan SpriteRenderer yang digerakkan Animator
                if (visualRoot != null)
                {
                    Transform layeredRoot = visualRoot.Find("LayeredRigRoot");
                    if (layeredRoot != null) layeredRoot.gameObject.SetActive(false);
                    Transform modularRoot = visualRoot.Find("ModularRigRoot");
                    if (modularRoot != null) modularRoot.gameObject.SetActive(false);
                }
                if (layeredRig != null) layeredRig.enabled = false;
                if (modularRig != null) modularRig.enabled = false;
                if (bodySpriteRenderer != null) bodySpriteRenderer.enabled = true;
                if (animator != null) animator.enabled = true;
            }

            if (animator != null && animator.enabled)
            {
                // Normal update mode agar animasi Aim ikut melambat sinematik saat slow-mo (Time.timeScale = 0.3)
                animator.updateMode = AnimatorUpdateMode.Normal;
            }

            if (playerMovement != null && bubbleParticles != null)
            {
                playerMovement.SetExternalBubbleControl(true);
            }

            if (squashStretch != null)
            {
                // PlayerDiveAnimator menggabungkan skala flipX + squashStretch pada VisualRoot
                squashStretch.AutoApplyToTarget = false;
                if (visualRoot != null) squashStretch.TargetVisual = visualRoot;
                squashStretch.SetPulse(idlePulseAmplitude, idlePulseFrequency);
            }
        }

        private void OnEnable()
        {
            if (harpoonSystem != null)
            {
                harpoonSystem.OnHarpoonFired += HandleHarpoonFired;
            }

            TryBindFishingGauge();
        }

        private void Start()
        {
            TryBindFishingGauge();
            ConfigureBubbleSystemDefaults();
        }

        private void OnDisable()
        {
            if (harpoonSystem != null)
            {
                harpoonSystem.OnHarpoonFired -= HandleHarpoonFired;
            }

            UnbindFishingGauge();
        }

        private void Update()
        {
            if (boundGauge == null)
            {
                TryBindFishingGauge();
            }

            float dt = Time.deltaTime;
            float udt = Time.unscaledDeltaTime;

            if (firePoseTimer > 0f) firePoseTimer = Mathf.Max(0f, firePoseTimer - udt);
            if (reactionTimer > 0f) reactionTimer = Mathf.Max(0f, reactionTimer - udt);

            bool isReeling = FishingGaugeUI.Instance != null && FishingGaugeUI.Instance.IsActive;
            bool isAiming  = !isReeling && harpoonSystem != null && harpoonSystem.IsAiming;
            bool isReacting = reactionTimer > 0f && !isReeling && !isAiming;
            bool isFiringPose = firePoseTimer > 0f && !isReeling && !isAiming;

            Vector2 moveInput = playerMovement != null ? playerMovement.MoveInput : Vector2.zero;
            bool isMoving = playerMovement != null && playerMovement.IsMoving && !isReeling;
            bool isSprinting = playerMovement != null && playerMovement.IsSprinting && !isReeling && !isAiming;

            if (isMoving && moveInput.sqrMagnitude > 0.001f)
            {
                lastSwimDir = moveInput.normalized;
            }

            // Trigger event Squash & Stretch pada transisi gerak & aim
            if (squashStretch != null)
            {
                if (isMoving && !wasMoving && !isAiming && !isReeling)
                {
                    squashStretch.TriggerHorizontalStretch(startSwimStretch);
                }
                else if (!isMoving && wasMoving && !isAiming && !isReeling && !isFiringPose)
                {
                    squashStretch.TriggerHorizontalSquash(stopSwimSquash);
                }

                if (isSprinting && !wasSprinting)
                {
                    squashStretch.TriggerHorizontalStretch(sprintBurstStretch);
                }

                if (isAiming && !wasAiming)
                {
                    squashStretch.TriggerVerticalSquash(aimEnterSquash);
                }

                UpdateContinuousPulse(isMoving, isSprinting, isAiming, isReeling);
            }

            wasMoving = isMoving;
            wasSprinting = isSprinting;
            wasAiming = isAiming;

            // Tentukan arah hadap & arah harpoon
            Vector2 targetLookDir = ResolveTargetAimDirection(isAiming, isReeling);
            UpdateFacing(isMoving, isAiming, isReeling, isFiringPose, moveInput, targetLookDir);
            if (turnTimer > 0f) turnTimer = Mathf.Max(0f, turnTimer - udt);
            if (!turnFacingInit) { turnFacingInit = true; turnLastFacingRight = facingRight; }
            // Dibandingkan dengan arah hadap frame lalu, supaya balik arah dari event (mis. tembak harpoon) juga ikut dianimasikan
            if (facingRight != turnLastFacingRight)
            {
                if (IsSpriteSheetMode)
                {
                    if (instantTurn)
                    {
                        // Mirror langsung: tidak ada animasi balik arah yang berjalan (lihat UpdateVisualTransform).
                        turnTimer = 0f;
                        turnIsArc = false;
                    }
                    else BeginSpriteTurn(isAiming || isReeling || isFiringPose);
                }
                else if (squashStretch != null)
                {
                    squashStretch.TriggerHorizontalSquash(turnAroundSquash);
                }
                turnLastFacingRight = facingRight;
            }

            // Transisi pose tegak <-> renang (SpriteSheet): sprite renang baru dipakai setelah badan selesai berputar
            bool wantsSwimPose = isMoving && !isAiming && !isReeling && !isReacting && !isFiringPose;
            if (IsArcTurning)
            {
                // Selama lengkungan badan tetap memakai sprite renang
                swimPoseBlend = 1f;
                spriteSwimPoseShown = true;
            }
            else if (IsSpriteSheetMode && allowSpriteTilt)
            {
                swimPoseBlend = Mathf.MoveTowards(swimPoseBlend, wantsSwimPose ? 1f : 0f, udt / Mathf.Max(0.01f, poseBlendDuration));
                spriteSwimPoseShown = wantsSwimPose && swimPoseBlend >= 0.999f;
            }
            else
            {
                swimPoseBlend = wantsSwimPose ? 1f : 0f;
                spriteSwimPoseShown = wantsSwimPose;
            }
            bool animMoving = IsArcTurning || ((IsSpriteSheetMode && wantsSwimPose) ? spriteSwimPoseShown : isMoving);
            bool animSprinting = isSprinting && animMoving;

            // Update parameter Animator
            UpdateAnimatorParameters(moveInput.magnitude, animMoving, animSprinting, isAiming, isReeling);

            // Update transform visual (bobbing, squash, recoil; plus tilt/flip jika bukan mode Layered 2.5D)
            UpdateVisualTransform(dt, udt, isMoving, isSprinting, isAiming, isReeling, isReacting, isFiringPose);

            // Update HarpoonPivot 360 derajat terlebih dahulu agar 2-Hand Harpoon Grip pada Layered 2.5D Rig 0-lag!
            bool harpoonShown = UpdateHarpoonVisual(udt, isAiming, isReeling, isReacting, targetLookDir);

            // Update Rig aktif (Layered 2.5D Hamburger atau Legacy 7-Part Modular)
            if (IsLayeredRigActive)
            {
                layeredRig.EvaluatePose(
                    dt,
                    udt,
                    isMoving,
                    isSprinting,
                    isAiming,
                    isReeling,
                    isReacting,
                    reactionWasSuccess,
                    isFiringPose,
                    facingRight,
                    lastSwimDir,
                    targetLookDir,
                    harpoonPivot,
                    harpoonShown);

                // Sinkronkan sortingOrder senjata tepat di antara tangan belakang & tangan depan
                if (harpoonGunRenderer != null && bodySpriteRenderer != null)
                {
                    harpoonGunRenderer.sortingOrder = bodySpriteRenderer.sortingOrder + layeredRig.RecommendedHarpoonSortingOffset;
                }
            }
            else if (IsLegacyModularRigActive)
            {
                modularRig.EvaluatePose(
                    dt,
                    udt,
                    isMoving,
                    isSprinting,
                    isAiming,
                    isReeling,
                    isReacting,
                    reactionWasSuccess,
                    isFiringPose,
                    facingRight,
                    targetLookDir);
            }

            // Update gelembung pixel-art sesuai state
            UpdateBubbles(isMoving, isSprinting, isAiming, isReeling);
        }

        // ─────────────────────── SPRITESHEET TURN ──────────────────────
        // Arah badan (heading) dalam derajat: 0 = kanan, 90 = atas, 180 = kiri.
        private static float HeadingFor(float facingSign, float pitch) => facingSign > 0f ? pitch : 180f - pitch;

        private static bool PathCrossesVertical(float from, float to, float vertical)
        {
            float lo = Mathf.Min(from, to), hi = Mathf.Max(from, to);
            float m = Mathf.Ceil((lo - vertical) / 360f);
            return vertical + 360f * m <= hi;
        }

        private void BeginSpriteTurn(bool aimPose)
        {
            float newSign = facingRight ? 1f : -1f;
            bool wasArc = IsArcTurning;
            bool swimPose = allowSpriteTilt && !aimPose && (spriteSwimPoseShown || wasArc);

            if (swimPose)
            {
                // Lengkungan renang: dari arah badan sekarang, lewat posisi tegak, ke arah baru
                float h0 = wasArc ? arcHeading : HeadingFor(-newSign, spritePitch);
                bool viaBottom = wasArc ? arcViaBottom : spritePitch < 0f;
                float vertical = viaBottom ? -90f : 90f;
                float target = HeadingFor(newSign, spritePitch);

                float bestWrap = 0f, bestDist = float.MaxValue;
                for (int k = -2; k <= 2; k++)
                {
                    float h1 = target + 360f * k;
                    // Berbalik di tengah lengkungan: ambil jalan terdekat kembali
                    if (!wasArc && !PathCrossesVertical(h0, h1, vertical)) continue;
                    float d = Mathf.Abs(h1 - h0);
                    if (d < bestDist) { bestDist = d; bestWrap = 360f * k; }
                }

                arcStartHeading = h0;
                arcHeading = h0;
                arcViaBottom = viaBottom;
                arcTargetWrap = bestWrap;
                turnIsArc = true;
                turnTotal = arcTurnDuration;
            }
            else
            {
                turnIsArc = false;
                turnTotal = aimPose ? aimTurnDuration : idleTurnDuration;
            }

            turnTotal = Mathf.Max(0.01f, turnTotal);
            turnTimer = turnTotal;
        }

        // ─────────────────────── EVENT HANDLERS ────────────────────────
        private void HandleHarpoonFired(Vector2 fireDir)
        {
            if (fireDir.sqrMagnitude > 0.001f)
            {
                lastAimDir = fireDir.normalized;
                if (Mathf.Abs(lastAimDir.x) > 0.05f)
                {
                    facingRight = lastAimDir.x >= 0f;
                }
            }

            firePoseTimer = firePoseDuration;
            harpoonRecoilAmount = harpoonRecoilDistance;
            bodyRecoilOffset = -lastAimDir * 0.14f;
            if (squashStretch != null) squashStretch.TriggerHorizontalSquash(fireRecoilSquash);

            if (IsLayeredRigActive)
            {
                layeredRig.TriggerFireImpulse();
            }
            else if (IsLegacyModularRigActive)
            {
                modularRig.TriggerFireImpulse();
            }

            if (animator != null && animator.enabled)
            {
                animator.ResetTrigger(HashFire);
                animator.SetTrigger(HashFire);
            }

            EmitFireBurstBubbles();
        }

        private void HandleMashPulse()
        {
            harpoonRecoilAmount = Mathf.Max(harpoonRecoilAmount, mashTugDistance);
            float facingSign = facingRight ? 1f : -1f;
            bodyRecoilOffset = new Vector2(-facingSign * 0.12f, 0.03f);
            if (squashStretch != null) squashStretch.TriggerHorizontalSquash(mashTugSquash);
            if (IsLayeredRigActive) layeredRig.TriggerMashTug();
            else if (IsLegacyModularRigActive) modularRig.TriggerMashTug();
        }

        private void HandleMinigameSuccess()
        {
            reactionTimer = catchReactionDuration;
            reactionWasSuccess = true;
            if (squashStretch != null) squashStretch.TriggerVerticalStretch(catchSuccessPop);
            if (IsLayeredRigActive) layeredRig.TriggerCatchReaction(true);
            else if (IsLegacyModularRigActive) modularRig.TriggerCatchReaction(true);

            if (animator != null && animator.enabled)
            {
                animator.ResetTrigger(HashCatchFail);
                animator.SetTrigger(HashCatchSuccess);
            }
        }

        private void HandleMinigameFailed()
        {
            reactionTimer = catchReactionDuration;
            reactionWasSuccess = false;
            float facingSign = facingRight ? 1f : -1f;
            bodyRecoilOffset = new Vector2(-facingSign * 0.18f, 0.02f);
            if (squashStretch != null) squashStretch.TriggerVerticalSquash(catchFailSquash);
            if (IsLayeredRigActive) layeredRig.TriggerCatchReaction(false);
            else if (IsLegacyModularRigActive) modularRig.TriggerCatchReaction(false);

            if (animator != null && animator.enabled)
            {
                animator.ResetTrigger(HashCatchSuccess);
                animator.SetTrigger(HashCatchFail);
            }
        }

        // ─────────────────────── ORIENTATION & AIM ─────────────────────
        private Vector2 ResolveTargetAimDirection(bool isAiming, bool isReeling)
        {
            Vector3 pivotOrigin = harpoonPivot != null ? harpoonPivot.position : transform.position;

            if (isReeling && FishingGaugeUI.Instance != null)
            {
                Transform target = null;
                if (FishingGaugeUI.Instance.CurrentFish != null)
                {
                    target = FishingGaugeUI.Instance.CurrentFish.transform;
                }
                else if (FishingGaugeUI.Instance.CurrentHarpoon != null)
                {
                    target = FishingGaugeUI.Instance.CurrentHarpoon.transform;
                }

                if (target != null)
                {
                    Vector2 dir = (Vector2)(target.position - pivotOrigin);
                    if (dir.sqrMagnitude > 0.001f)
                    {
                        lastAimDir = dir.normalized;
                        return lastAimDir;
                    }
                }
            }

            if (isAiming && harpoonSystem != null && harpoonSystem.AimDirection.sqrMagnitude > 0.001f)
            {
                lastAimDir = harpoonSystem.AimDirection.normalized;
                return lastAimDir;
            }

            if (harpoonSystem != null && harpoonSystem.LastActiveProjectile != null)
            {
                Vector2 dir = (Vector2)(harpoonSystem.LastActiveProjectile.transform.position - pivotOrigin);
                if (dir.sqrMagnitude > 0.001f)
                {
                    lastAimDir = dir.normalized;
                    return lastAimDir;
                }
            }

            return lastAimDir;
        }

        private void UpdateFacing(bool isMoving, bool isAiming, bool isReeling, bool isFiringPose, Vector2 moveInput, Vector2 aimDir)
        {
            if (isReeling || isAiming || isFiringPose)
            {
                if (Mathf.Abs(aimDir.x) > 0.06f)
                {
                    facingRight = aimDir.x >= 0f;
                }
            }
            else if (isMoving && Mathf.Abs(moveInput.x) > 0.05f)
            {
                facingRight = moveInput.x >= 0f;
            }
        }

        // ─────────────────────── ANIMATOR SYNC ─────────────────────────
        private void UpdateAnimatorParameters(float speed, bool isMoving, bool isSprinting, bool isAiming, bool isReeling)
        {
            if (animator == null || !animator.enabled) return;

            animator.SetFloat(HashSpeed, speed);
            animator.SetBool(HashIsMoving, isMoving);
            animator.SetBool(HashIsSprinting, isSprinting);
            animator.SetBool(HashIsAiming, isAiming);
            animator.SetBool(HashIsReeling, isReeling);
        }

        // ─────────────────────── VISUAL TRANSFORM ──────────────────────
        private void UpdateVisualTransform(
            float dt,
            float udt,
            bool isMoving,
            bool isSprinting,
            bool isAiming,
            bool isReeling,
            bool isReacting,
            bool isFiringPose)
        {
            if (visualRoot == null) return;

            bobClock += dt;
            float facingSign = facingRight ? 1f : -1f;

            bool layeredActive = IsLayeredRigActive;

            // 1. Target rotasi badan (pada Layered 2.5D Rig, seluruh rotasi 3D yaw/pitch/roll ditangani langsung oleh AcepLayeredRigAnimator)
            bool useStreamlinePitch = isMoving && !isAiming && !isReeling && !isReacting && !isFiringPose;
            // Balik arah pose tegak: paruh pertama masih memakai arah lama (lengkungan renang menentukan sendiri di bawah)
            float visualSign = (IsTurning && !turnIsArc && TurnProgress < 0.5f) ? -facingSign : facingSign;
            float turnThickness = 1f;   // skala lokal Y selama lengkungan renang
            float uprightTurnBump = (IsTurning && !turnIsArc) ? 1f - Mathf.Abs(TurnProgress - 0.5f) / 0.5f : 0f;

            if (layeredActive || (IsSpriteSheetMode && !allowSpriteTilt))
            {
                // Layered: rotasi ditangani rig 2.5D. SpriteSheet tanpa tilt: tidak diputar, hanya di-flip.
                currentBodyAngleZ = 0f;
                visualRoot.localRotation = Quaternion.identity;
            }
            else if (IsSpriteSheetMode)
            {
                float targetPitch = 0f;
                if (useStreamlinePitch)
                {
                    float rawPitch = Mathf.Atan2(lastSwimDir.y, Mathf.Max(0.001f, Mathf.Abs(lastSwimDir.x))) * Mathf.Rad2Deg;
                    targetPitch = Mathf.Clamp(rawPitch, -spriteMaxPitch, spriteMaxPitch);
                }
                spritePitch = Mathf.Lerp(spritePitch, targetPitch, 1f - Mathf.Exp(-spritePitchSmoothSpeed * udt));

                if (IsArcTurning)
                {
                    // Lengkungan: heading bergerak dari arah lama ke arah baru lewat posisi tegak.
                    // Target mengikuti sudut renang terbaru, jadi di akhir lengkungan tidak ada loncatan.
                    float p = TurnProgress;
                    float eased = p < 0.5f ? 2f * p * p : 1f - 2f * (1f - p) * (1f - p);
                    float h1 = HeadingFor(facingSign, spritePitch) + arcTargetWrap;
                    arcHeading = Mathf.Lerp(arcStartHeading, h1, eased);

                    float c = Mathf.Cos(arcHeading * Mathf.Deg2Rad);
                    visualSign = c >= 0f ? 1f : -1f;
                    float unityAngle = visualSign > 0f ? arcHeading : arcHeading - 180f;
                    currentBodyAngleZ = Mathf.DeltaAngle(0f, unityAngle);

                    // Menipis saat badan mendekati tegak; pencerminan terjadi saat paling tipis
                    float thinZone = Mathf.Max(0.01f, Mathf.Sin(arcTurnThinAngle * Mathf.Deg2Rad));
                    turnThickness = 1f - (1f - arcTurnMinThickness) * Mathf.Clamp01(1f - Mathf.Abs(c) / thinZone);
                }
                else
                {
                    // Sprite renang (horizontal) cukup dimiringkan sebesar pitch.
                    // Sprite tegak (idle) direbahkan bertahap -90° ke arah renang, jadi saat ganti sprite posisinya nyambung.
                    float angle = spriteSwimPoseShown
                        ? spritePitch
                        : Mathf.SmoothStep(0f, 1f, swimPoseBlend) * (spritePitch - 90f);
                    if (isReeling)
                    {
                        angle += Mathf.Sin(Time.unscaledTime * reelShakeFrequency) * 3.5f;
                    }
                    currentBodyAngleZ = angle * visualSign;
                }
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, currentBodyAngleZ);
            }
            else
            {
                float targetAngleZ = 0f;

                if (useStreamlinePitch)
                {
                    // Hitung sudut pitch dalam [-90, +90] terhadap sisi hadap saat ini
                    float rawPitch = Mathf.Atan2(lastSwimDir.y, Mathf.Max(0.001f, Mathf.Abs(lastSwimDir.x))) * Mathf.Rad2Deg;
                    float clampedPitch = Mathf.Clamp(rawPitch, -maxDivePitch, maxClimbPitch);

                    // Karena localScale.x = -1 diterapkan sebelum rotasi di Unity,
                    // mengalikan dengan facingSign memastikan kepala selalu menunjuk arah renang & tabung O2 tetap di atas!
                    targetAngleZ = clampedPitch * facingSign;
                }
                else if (isReeling)
                {
                    // Getaran miring halus saat menahan tarikan ikan
                    targetAngleZ = Mathf.Sin(Time.unscaledTime * reelShakeFrequency) * 3.5f * facingSign;
                }

                float rotSpeed = useStreamlinePitch ? tiltSmoothSpeed : uprightReturnSpeed;
                currentBodyAngleZ = Mathf.LerpAngle(currentBodyAngleZ, targetAngleZ, 1f - Mathf.Exp(-rotSpeed * udt));
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, currentBodyAngleZ);
            }

            // 2. Bobbing bawah air + recoil + getaran reel
            Vector3 bobOffset = Vector3.zero;
            if (isReeling)
            {
                float shakeX = Mathf.Sin(Time.unscaledTime * reelShakeFrequency) * reelShakeAmplitude;
                float shakeY = Mathf.Cos(Time.unscaledTime * reelShakeFrequency * 1.3f) * (reelShakeAmplitude * 0.6f);
                bobOffset = new Vector3(shakeX, shakeY, 0f);
            }
            else if (isReacting)
            {
                float progress = 1f - (reactionTimer / Mathf.Max(0.01f, catchReactionDuration));
                if (reactionWasSuccess)
                {
                    float hop = Mathf.Sin(progress * Mathf.PI) * 0.14f;
                    bobOffset = new Vector3(0f, hop, 0f);
                }
                else
                {
                    float wobble = Mathf.Sin(progress * Mathf.PI * 3f) * 0.04f * (1f - progress);
                    bobOffset = new Vector3(wobble, 0f, 0f);
                }
            }
            else if (useStreamlinePitch)
            {
                float freq = isSprinting ? swimWaveFrequency * 1.45f : swimWaveFrequency;
                float amp  = isSprinting ? swimWaveAmplitude * 0.85f : swimWaveAmplitude;
                Vector2 perp = new Vector2(-lastSwimDir.y, lastSwimDir.x);
                Vector2 wave = perp * (Mathf.Sin(bobClock * freq) * amp);
                bobOffset = new Vector3(wave.x, wave.y, 0f);
            }
            else
            {
                // Idle / Aim float bobbing tenang
                float yBob = Mathf.Sin(bobClock * idleBobFrequency) * idleBobAmplitude;
                float xBob = Mathf.Cos(bobClock * idleBobFrequency * 0.5f) * (idleBobAmplitude * 0.25f);
                bobOffset = new Vector3(xBob, yBob, 0f);
            }

            bodyRecoilOffset = Vector2.Lerp(bodyRecoilOffset, Vector2.zero, 1f - Mathf.Exp(-harpoonRecoilRecoverSpeed * udt));
            Vector3 turnHop = Vector3.up * (uprightTurnHop * uprightTurnBump);
            visualRoot.localPosition = visualBaseLocalPos + bobOffset + turnHop + (Vector3)bodyRecoilOffset;

            // 3. Flip horizontal & Damped Spring Squash-Stretch + Continuous Pulse
            // Pada Layered 2.5D Rig, scale.x selalu positif agar 3D yaw turnaround lewat depan berjalan mulus tanpa flip instan!
            float scaleFlipX = layeredActive ? 1f : visualSign;
            // Balik arah pose tegak: menipis ke tengah, dicerminkan, lalu melebar lagi
            float turnWidth = 1f - (1f - uprightTurnMinWidth) * uprightTurnBump;
            Vector2 squashMul = squashStretch != null ? squashStretch.CurrentScaleMultiplier : Vector2.one;
            visualRoot.localScale = new Vector3(
                scaleFlipX * turnWidth * visualBaseLocalScale.x * squashMul.x,
                turnThickness * visualBaseLocalScale.y * squashMul.y,
                1f
            );
        }

        // ─────────────────────── HARPOON PIVOT 360° ────────────────────
        private bool UpdateHarpoonVisual(float udt, bool isAiming, bool isReeling, bool isReacting, Vector2 aimDir)
        {
            if (harpoonPivot == null) return false;

            bool hasActiveHarpoon = harpoonSystem != null && harpoonSystem.HasActiveHarpoon;
            bool showGun = !isReacting && (isAiming || isReeling || firePoseTimer > 0f || hasActiveHarpoon);

            if (harpoonGunRenderer != null)
            {
                harpoonGunRenderer.enabled = showGun;
                if (bodySpriteRenderer != null)
                {
                    harpoonGunRenderer.sortingLayerID = bodySpriteRenderer.sortingLayerID;
                    if (!IsLayeredRigActive)
                    {
                        harpoonGunRenderer.sortingOrder = bodySpriteRenderer.sortingOrder + (IsLegacyModularRigActive ? 3 : 1);
                    }
                }
            }

            harpoonRecoilAmount = Mathf.Lerp(harpoonRecoilAmount, 0f, 1f - Mathf.Exp(-harpoonRecoilRecoverSpeed * udt));

            float facingSign = facingRight ? 1f : -1f;
            Vector3 anchor = new Vector3(harpoonShoulderOffset.x * facingSign, harpoonShoulderOffset.y, 0f);
            if (visualRoot != null)
            {
                anchor += (visualRoot.localPosition - visualBaseLocalPos);
            }

            Vector2 dir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : new Vector2(facingSign, 0f);
            anchor -= (Vector3)(dir * harpoonRecoilAmount);
            harpoonPivot.localPosition = anchor;

            float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            harpoonPivot.localRotation = Quaternion.Euler(0f, 0f, angleDeg);

            // Cegah senjata terbalik saat membidik ke belahan kiri
            bool pointingLeft = Mathf.Abs(angleDeg) > 90f;
            if (harpoonGunRenderer != null)
            {
                harpoonGunRenderer.flipY = pointingLeft;
            }

            // Mirror offset Y FirePoint agar moncong laras selalu sejajar garis bidik & tali
            if (firePoint != null && firePoint.parent == harpoonPivot)
            {
                Vector3 fp = firePoint.localPosition;
                float absY = Mathf.Abs(fp.y);
                if (absY > 0.0001f)
                {
                    fp.y = pointingLeft ? -absY : absY;
                    firePoint.localPosition = fp;
                }
            }

            return showGun;
        }

        // ─────────────────────── BUBBLE PARTICLES ──────────────────────
        private void ConfigureBubbleSystemDefaults()
        {
            if (bubbleParticles == null) return;

            var main = bubbleParticles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true;
            main.loop = true;

            if (!bubbleParticles.isPlaying)
            {
                bubbleParticles.Play();
            }
        }

        private void UpdateBubbles(bool isMoving, bool isSprinting, bool isAiming, bool isReeling)
        {
            if (bubbleParticles == null) return;

            var emission = bubbleParticles.emission;
            emission.enabled = true;

            float facingSign = facingRight ? 1f : -1f;
            float targetRate;
            Vector3 emitterPos;

            if (isReeling)
            {
                targetRate = reelBubbleRate;
                emitterPos = new Vector3(-facingSign * 0.15f, -0.45f, 0f);
            }
            else if (isSprinting)
            {
                targetRate = sprintBubbleRate;
                emitterPos = (Vector3)(-lastSwimDir * 0.65f);
            }
            else if (isMoving && !isAiming)
            {
                targetRate = swimBubbleRate;
                emitterPos = (Vector3)(-lastSwimDir * 0.52f);
            }
            else
            {
                // Gelembung napas pelan dari sekitar goggles/mulut
                targetRate = idleBubbleRate;
                emitterPos = new Vector3(facingSign * 0.24f, 0.30f, 0f);
            }

            emission.rateOverTime = targetRate;
            bubbleParticles.transform.localPosition = emitterPos;
        }

        private void EmitFireBurstBubbles()
        {
            if (bubbleParticles == null || fireBurstBubbleCount <= 0) return;

            Vector3 spawnPos = firePoint != null ? firePoint.position : transform.position;
            var emitParams = new ParticleSystem.EmitParams
            {
                position = spawnPos,
                applyShapeToPosition = false
            };

            for (int i = 0; i < fireBurstBubbleCount; i++)
            {
                Vector2 spread = lastAimDir * Random.Range(0.8f, 2.2f) + Random.insideUnitCircle * 0.7f;
                emitParams.velocity = new Vector3(spread.x, spread.y + 0.35f, 0f);
                emitParams.startSize = Random.Range(0.08f, 0.18f);
                emitParams.startLifetime = Random.Range(0.35f, 0.75f);
                bubbleParticles.Emit(emitParams, 1);
            }
        }

        // ─────────────────────── HELPERS ───────────────────────────────
        private void UpdateContinuousPulse(bool isMoving, bool isSprinting, bool isAiming, bool isReeling)
        {
            if (squashStretch == null) return;

            if (isReeling)
            {
                squashStretch.SetPulse(reelPulseAmplitude, reelPulseFrequency);
            }
            else if (isAiming)
            {
                squashStretch.SetPulse(aimPulseAmplitude, aimPulseFrequency);
            }
            else if (isSprinting)
            {
                squashStretch.SetPulse(sprintPulseAmplitude, sprintPulseFrequency);
            }
            else if (isMoving)
            {
                squashStretch.SetPulse(swimPulseAmplitude, swimPulseFrequency);
            }
            else
            {
                squashStretch.SetPulse(idlePulseAmplitude, idlePulseFrequency);
            }
        }

        private void ResolveReferences()
        {
            if (playerMovement == null) playerMovement = GetComponent<PlayerMovement>();
            if (harpoonSystem == null)  harpoonSystem = GetComponent<HarpoonSystem>();
            if (squashStretch == null)  squashStretch = GetComponent<CharacterSquashStretch>();
            if (squashStretch == null)  squashStretch = gameObject.AddComponent<CharacterSquashStretch>();

            if (visualRoot == null)
            {
                Transform foundVisual = transform.Find("VisualRoot");
                if (foundVisual != null) visualRoot = foundVisual;
            }

            if (animator == null)
            {
                animator = visualRoot != null
                    ? visualRoot.GetComponent<Animator>()
                    : GetComponentInChildren<Animator>();
            }

            if (bodySpriteRenderer == null && visualRoot != null)
            {
                bodySpriteRenderer = visualRoot.GetComponent<SpriteRenderer>();
            }

            if (harpoonPivot == null)
            {
                harpoonPivot = transform.Find("HarpoonPivot");
            }

            if (harpoonGunRenderer == null && harpoonPivot != null)
            {
                harpoonGunRenderer = harpoonPivot.GetComponentInChildren<SpriteRenderer>();
            }

            if (firePoint == null && harpoonPivot != null)
            {
                firePoint = harpoonPivot.Find("FirePoint");
            }

            if (bubbleParticles == null)
            {
                Transform foundVfx = transform.Find("VFX_AcepBubbles");
                if (foundVfx != null) bubbleParticles = foundVfx.GetComponent<ParticleSystem>();
                if (bubbleParticles == null) bubbleParticles = GetComponentInChildren<ParticleSystem>();
            }
        }

        private void TryBindFishingGauge()
        {
            if (boundGauge != null) return;
            if (FishingGaugeUI.Instance == null) return;

            boundGauge = FishingGaugeUI.Instance;
            boundGauge.OnMashPulse += HandleMashPulse;
            boundGauge.onMinigameSuccess.AddListener(HandleMinigameSuccess);
            boundGauge.onMinigameFailed.AddListener(HandleMinigameFailed);
        }

        private void UnbindFishingGauge()
        {
            if (boundGauge == null) return;

            boundGauge.OnMashPulse -= HandleMashPulse;
            boundGauge.onMinigameSuccess.RemoveListener(HandleMinigameSuccess);
            boundGauge.onMinigameFailed.RemoveListener(HandleMinigameFailed);
            boundGauge = null;
        }
    }
}
