// FpsWeapon.cs — v2.7.7: FPS 武器系統 + 現代化 UI/UX + 命中碰撞效果 + 高對比 HUD
//
// 功能:
//   1. 雙手持槍視模(程序化基本幾何,掛於攝影機;獨立圖層 + 獨立攝影機,不穿模)
//   2. 射擊(命中掃描 Raycast 150m + 槍口閃光 + 彈道線 + 命中碰撞效果 + 程序槍聲)
//   3. 現代化準星(動態張開 + 黑色描邊確保高對比;命中標記動畫 + 陰影)
//   4. 彈藥系統(彈匣 + 自動裝填 + 裝填進度 HUD;高對比深色面板 + 文字陰影)
//   5. 視模動態(行走 bob + 視角搖晃 sway + 後座力 kick)
//   6. 現代化射擊按擊按鈕(徑向漸層 + 槍圖示 + 按下縮放動畫 + 發光環)
//
// v2.7.7 修正:
//   - HUD 文字/背景對比不足(亮背景上看不見)→ 深色面板(0.82 不透明)+ 文字陰影 + 描邊
//   - 命中無可見碰撞效果 → 命中點生成 spark(亮白核心)+ glow(橙色光暈)+
//     閃光燈(PointLight)+ 4 片碎屑(物理拋飛 + 重力 + 縮減)
//
// 輸入:
//   桌面(Editor/Standalone):滑鼠左鍵射擊(長按連發);R 鍵手動裝填
//   行動(iPhone):左側射擊按鈕(OnGUI,位於左側移動搖桿上方;長按連發。
//                觸控區域由 TouchPlayerController.IsTouchOnFireButton 排除移動搖桿)
//
// 架構:
//   - 主攝影機(FPS 玩家)剔除 Viewmodel 圖層(8),僅渲染世界。TouchPlayerController
//     每幀以 Euler(_pitch,_yaw,0) 覆寫其旋轉 → 本腳本「不」改動主攝影機旋轉,
//     後座力為「視模視覺後座」(視模攝影機傾斜 + 視模根位移/旋轉),瞄準射線不受污染。
//   - 視模攝影機(主攝影機子物件)僅渲染 Viewmodel 圖層,Clear Flags=Depth,
//     nearClip=0.01 → 槍械永遠在最上層,不穿入建物/地形。
//   - 視模(槍+手)皆在 Viewmodel 圖層,無 Collider(不影響地面射線/射擊射線)。
//
// 由 SetupScene.cs 自動掛載至攝影機(與 TouchPlayerController 同一 GameObject)。

using System.Collections.Generic;
using UnityEngine;

namespace HKGrid.Fps
{
    /// <summary>
    /// FPS 武器:雙手持槍視模 + 射擊 + 現代化 UI/UX。掛於攝影機。
    /// 與 TouchPlayerController 共存(同 GameObject),不影響移動/視角/地面跟隨。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FpsWeapon : MonoBehaviour
    {
        // ── 圖層常量 ──
        private const int VIEWMODEL_LAYER = 8;  // 視模圖層(與世界分離,不穿模)

        // ── 射擊設定 ──
        [Header("射擊")]
        [Tooltip("射擊間隔(秒)。0.1s = 600 RPM")]
        public float fireInterval = 0.1f;
        [Tooltip("最大射程(m)。命中掃描 Raycast 距離。v2.7.7:150m(真實香港街區交戰距離)")]
        public float range = 150f;
        [Tooltip("槍口閃光持續幀數")]
        public int muzzleFlashFrames = 2;
        [Tooltip("彈道線持續時間(秒)")]
        public float tracerDuration = 0.05f;
        [Tooltip("命中碰撞效果持續時間(秒)。v2.7.7:spark+glow+light+碎屑")]
        public float impactDuration = 0.4f;

        // ── 彈藥系統(v2.7.6)──
        [Header("彈藥(v2.7.6)")]
        [Tooltip("彈匣容量")]
        public int magazineSize = 30;
        [Tooltip("裝填時間(秒)")]
        public float reloadTime = 1.5f;
        [Tooltip("低彈量警示門檻(占彈匣容量比例,低於則 HUD 變紅)")]
        [Range(0f, 0.5f)]
        public float lowAmmoThreshold = 0.3f;

        // v2.7.7:iOS IPA 上彈藥 HUD 顯示過小 → 行動平台放大 2.5×;Unity Editor 不變(1×)。
        [Header("HUD 縮放(v2.7.7)")]
        [Tooltip("行動平台(iOS IPA)HUD 縮放倍率。Unity Editor/Standalone 一律 1×(不放大)")]
        [Range(1f, 4f)]
        public float mobileHudScale = 2.5f;

        // ── 視模設定 ──
        [Header("視模(槍+手)")]
        [Tooltip("視模位置(相對攝影機。右下前方=FPS 標準姿勢)")]
        public Vector3 viewmodelPosition = new Vector3(0.18f, -0.16f, 0.35f);
        [Tooltip("視模旋轉(度)。0=槍口朝前(+Z,與攝影機同向)")]
        public Vector3 viewmodelRotation = new Vector3(0f, 0f, 0f);
        [Tooltip("行走搖晃幅度(m)")]
        public float bobAmplitude = 0.008f;
        [Tooltip("行走搖晃頻率")]
        public float bobFrequency = 10f;
        [Tooltip("閒置呼吸幅度(m)")]
        public float idleSwayAmplitude = 0.004f;

        // ── 視角搖晃 sway(v2.7.6)──
        [Header("視角搖晃 sway(v2.7.6)")]
        [Tooltip("轉動視角時視模旋轉搖晃強度(度/度)")]
        public float swayRotAmount = 0.8f;
        [Tooltip("轉動視角時視模位移搖晃強度(m/度)")]
        public float swayPosAmount = 0.0012f;
        [Tooltip("搖晃回正平滑度(越大越快回正)")]
        public float swaySmooth = 10f;

        // ── 後座力 recoil(v2.7.6,視模視覺後座)──
        [Header("後座力 recoil(v2.7.6)")]
        [Tooltip("每發視模攝影機上傾(度)")]
        public float recoilCamKick = 3f;
        [Tooltip("每發視模根後退(m,本地 -Z)")]
        public float recoilVmKickBack = 0.04f;
        [Tooltip("每發視模根上抬(m,本地 +Y)")]
        public float recoilVmKickUp = 0.03f;
        [Tooltip("每發視模根上仰(度)")]
        public float recoilVmKickPitch = 6f;
        [Tooltip("後座力回正速度(越大越快)")]
        public float recoilRecoverSpeed = 10f;
        [Tooltip("水平後座力隨機散布(度)")]
        public float recoilYawJitter = 0.6f;

        // ── 準星設定(動態)──
        [Header("準星(動態)")]
        public float crosshairSize = 18f;       // 單臂長度(像素)
        public float crosshairGap = 5f;         // 中心基準間隙(像素)
        public float crosshairMaxGap = 28f;     // 張開最大間隙(像素)
        public float crosshairThickness = 3f;   // 線寬(像素)
        public Color crosshairColor = new Color(0.8f, 1f, 0.8f, 0.95f);
        public Color crosshairHitColor = new Color(1f, 0.35f, 0.35f, 0.98f);
        [Tooltip("每發射擊準星張開量(像素)")]
        public float crosshairBloomPerShot = 6f;
        [Tooltip("移動時準星張開量(像素/(m/s))")]
        public float crosshairBloomPerSpeed = 0.5f;
        [Tooltip("準星張開回正速度")]
        public float crosshairBloomRecover = 12f;

        // ── 命中標記(v2.7.6 動畫)──
        [Header("命中標記(v2.7.6)")]
        public float hitMarkerDuration = 0.25f;
        public float hitMarkerPopScale = 1.5f;
        public Color hitMarkerColor = new Color(1f, 0.85f, 0.3f, 1f);

        // ── 射擊按鈕(行動,現代化)──
        [Header("射擊按鈕(行動,v2.7.6)")]
        public float fireButtonSize = 110f;
        public float fireButtonMargin = 24f;
        [Tooltip("射擊按鈕水平位置:True=左側(移動搖桿上方),False=右下角(舊位置)")]
        public bool fireButtonOnLeft = true;
        [Tooltip("射擊按鈕垂直中心(0=底,1=頂)。0.5=垂直置中(左搖桿上方)")]
        [Range(0.1f, 0.9f)]
        public float fireButtonVerticalCenter = 0.5f;
        [Tooltip("按下時縮放比例(0.9=縮小 10%)")]
        [Range(0.7f, 1f)]
        public float fireButtonPressScale = 0.9f;
        [Tooltip("按下縮放平滑度")]
        public float fireButtonScaleSmooth = 18f;
        public Color fireButtonColor = new Color(0.18f, 0.22f, 0.28f, 0.85f);
        public Color fireButtonEdgeColor = new Color(0.45f, 0.55f, 0.65f, 0.9f);
        public Color fireButtonPressedColor = new Color(1f, 0.45f, 0.25f, 0.9f);
        public Color fireButtonGlowColor = new Color(1f, 0.5f, 0.3f, 0.35f);

        /// <summary>射擊按鈕螢幕矩形(供 TouchPlayerController 排除該區域觸控)。</summary>
        public static Rect FireButtonRect = Rect.zero;

        // ── 音效 ──
        [Header("音效")]
        [Tooltip("槍聲音效(選填)。指派免版權 .wav/.ogg 後使用該音效;留空=程序化生成(零授權、無外部資源)")]
        public AudioClip customGunshotClip;
        [Tooltip("槍聲播放音量(0–1)。iPhone 外放建議 0.85–1.0")]
        [Range(0f, 1f)]
        public float gunshotVolume = 0.9f;
        [Tooltip("命中提示音量(0–1)")]
        [Range(0f, 1f)]
        public float hitSoundVolume = 0.5f;

        // ── 內部狀態 ──
        private Camera _mainCam;
        private Camera _vmCam;            // 視模攝影機
        private Transform _weaponRoot;    // 視模根(槍+手的父物件)
        private Transform _muzzleTip;     // 槍口(閃光/彈道線起點)
        private Light _muzzleLight;       // 槍口閃光燈
        private Renderer _muzzleQuad;     // 槍口閃光面板
        private int _muzzleFlashRemaining; // 閃光剩餘幀

        private float _lastFireTime = -Mathf.Infinity;
        private bool _fireHeld;           // 射擊鍵按住中(自動連發)
        private bool _isMobile;

        // 彈道線(一條 LineRenderer 重用)
        private LineRenderer _tracer;
        private float _tracerHideTime;

        // 命中碰撞效果(v2.7.7:spark + glow + light + debris,物件池)
        // 每個 ImpactFX = 一組(sparkQuad, glowQuad, light, debris[4]);啟用/停用整組重用。
        private readonly List<ImpactFX> _impacts = new List<ImpactFX>();
        private readonly List<float> _impactHideTimes = new List<float>();

        // v2.7.7: ImpactFX 結構(spark 亮白核心 + glow 橙光暈 + PointLight + 4 片碎屑)
        private struct ImpactFX
        {
            public Transform root;          // 整組父物件(便於整組 SetActive)
            public Renderer spark;          // 亮白核心 quad(快速閃爍)
            public Renderer glow;           // 橙色光暈 quad(較大,慢淡出)
            public Light light;             // 命中點閃光燈(照亮世界幾何)
            public Transform[] debris;      // 4 片碎屑(拋飛 + 重力 + 縮減)
            public Vector3[] debrisVel;     // 各碎屑初始速度(世界空間)
        }

        // 準星命中偵測 + 動態張開
        private bool _crosshairOnTarget;
        private float _crosshairBloom;    // 當前額外張開量(像素)
        private float _crosshairGapCurrent;

        // 命中標記(動畫)
        private float _hitMarkerStart = -Mathf.Infinity;

        // 彈藥
        private int _currentAmmo;
        private bool _isReloading;
        private float _reloadEndTime;

        // 視模動態
        private Vector3 _weaponBaseLocalPos;
        private Quaternion _weaponBaseLocalRot;
        private float _bobPhase;
        private Vector3 _bobOffset;
        private Quaternion _swayRot = Quaternion.identity;
        private Vector3 _swayPos;
        private Vector3 _prevCamEuler;

        // 後座力(視模視覺)
        private float _recoilCamTilt;          // 視模攝影機上傾(度,正值=上)
        private float _recoilVmPitch;          // 視模根上仰(度)
        private Vector3 _recoilVmPos;          // 視模根位移(本地)
        private float _recoilYaw;              // 視模攝影機水平偏(度)

        // 射擊按鈕視覺
        private float _fireButtonScale = 1f;
        private Texture2D _fireButtonTex;
        private Texture2D _fireButtonGlowTex;

        // 音效
        private AudioSource _audio;
        private AudioClip _gunshotClip;
        private AudioClip _hitClip;

        // 材質快取(程序化建立,不需外部資源)
        private Material _matBody, _matBarrel, _matGrip, _matMag, _matSight, _matHand, _matMuzzle, _matTracer, _matImpact, _matSpark, _matGlow, _matDebris;

        private void Awake()
        {
            _mainCam = GetComponent<Camera>();
            _isMobile = Application.isMobilePlatform || Input.touchSupported;

            Debug.Log($"[FpsWeapon] Awake: isMobile={_isMobile}, hasCamera={_mainCam != null}, " +
                      $"mousePresent={Input.mousePresent}, touchSupported={Input.touchSupported}");

            SetupViewmodelCamera();
            CreateMaterials();
            BuildViewmodel();
            SetupAudio();
            CreateTracer();
            BuildFireButtonTextures();

            // v2.7.6: 提前計算射擊按鈕矩形,讓 TouchPlayerController.IsTouchOnFireButton
            // 從第一幀起即生效(否則第一幀 FireButtonRect=zero → 觸控被誤判為移動搖桿)。
            FireButtonRect = ComputeFireButtonRect();

            // 彈藥初始化
            _currentAmmo = magazineSize;
            _crosshairGapCurrent = crosshairGap;
            _prevCamEuler = transform.eulerAngles;

            Debug.Log("[FpsWeapon] v2.7.7 初始化完成:視模 + 現代化準星(描邊)+ 彈藥 HUD(高對比 + 行動 2.5×)+ 命中碰撞效果 + 後座力 + 搖晃 已就緒");
        }

        // ── 視模攝影機 ─────────────────────────────────────────

        private void SetupViewmodelCamera()
        {
            // 視模攝影機:主攝影機子物件,僅渲染 Viewmodel 圖層
            var vmGo = new GameObject("ViewmodelCamera");
            vmGo.transform.SetParent(transform, false);
            vmGo.transform.localPosition = Vector3.zero;
            vmGo.transform.localRotation = Quaternion.identity;

            _vmCam = vmGo.AddComponent<Camera>();
            _vmCam.clearFlags = CameraClearFlags.Depth;     // 只清深度,色彩由主攝影機提供
            _vmCam.cullingMask = 1 << VIEWMODEL_LAYER;       // 僅渲染視模圖層
            _vmCam.depth = _mainCam.depth + 1;               // 在主攝影機之後渲染(蓋在最上層)
            _vmCam.nearClipPlane = 0.01f;                     // 極近裁切面,槍械不裁切
            _vmCam.farClipPlane = 10f;
            _vmCam.fieldOfView = _mainCam.fieldOfView;
            _vmCam.enabled = true;

            // 主攝影機剔除 Viewmodel 圖層(世界不渲染槍械)
            _mainCam.cullingMask &= ~(1 << VIEWMODEL_LAYER);
        }

        // ── 材質建立(Unlit/Color,無需光照)──

        private void CreateMaterials()
        {
            // Unlit/Color 為內建著色器,理論上永遠可用;BuildIOS.EnsureGltfFastShadersIncluded()
            // 已將其加入 Always Included Shaders。但防禦性回退:若 shader stripping 仍移除它,
            // Shader.Find 回傳 null 會使 new Material(null) 擲回 ArgumentNullException →
            // Awake 中斷 → 整個 FPS 系統(視模/音效/準星)失效。回退至任一可用內建著色器。
            var unlit = Shader.Find("Unlit/Color");
            if (unlit == null)
            {
                unlit = Shader.Find("UI/Default")
                        ?? Shader.Find("Sprites/Default")
                        ?? Shader.Find("Hidden/InternalErrorShader");
                Debug.LogWarning("[FpsWeapon] Unlit/Color 著色器找不到(可能被 stripping 移除)," +
                                 $"已回退至:{(unlit != null ? unlit.name : "null(無可用著色器)")}");
            }

            _matBody   = NewMat(unlit, new Color(0.22f, 0.22f, 0.24f));  // 深灰
            _matBarrel = NewMat(unlit, new Color(0.16f, 0.16f, 0.18f));  // 更深灰
            _matGrip   = NewMat(unlit, new Color(0.18f, 0.14f, 0.10f));  // 深棕
            _matMag    = NewMat(unlit, new Color(0.12f, 0.12f, 0.14f));  // 近黑
            _matSight  = NewMat(unlit, new Color(0.05f, 0.05f, 0.05f));  // 黑
            _matHand   = NewMat(unlit, new Color(0.82f, 0.68f, 0.55f));  // 膚色
            _matMuzzle = NewMat(unlit, new Color(1f, 0.92f, 0.55f));     // 亮黃(槍口閃光)
            _matTracer = NewMat(unlit, new Color(1f, 0.85f, 0.3f));      // 黃(彈道線)
            _matImpact = NewMat(unlit, new Color(1f, 0.7f, 0.2f));       // 橙(命中火花,舊版相容)
            // v2.7.7:命中碰撞效果專用材質(spark 亮白核心、glow 橙色光暈、debris 暗橙碎屑)
            _matSpark  = NewMat(unlit, new Color(1f, 0.96f, 0.78f));     // 亮白黃(高溫核心)
            _matGlow   = NewMat(unlit, new Color(1f, 0.55f, 0.18f));     // 橙(光暈)
            _matDebris = NewMat(unlit, new Color(0.95f, 0.6f, 0.15f));   // 暗橙(碎屑)
        }

        private static Material NewMat(Shader shader, Color color)
        {
            var m = new Material(shader);
            m.color = color;
            return m;
        }

        // ── 視模建立(槍+手,程序化基本幾何)──────────────────

        private void BuildViewmodel()
        {
            // 視模根(所有槍械零件的父物件,方便整體位移/搖晃)
            var rootGo = new GameObject("WeaponRoot");
            rootGo.transform.SetParent(_vmCam.transform, false);
            rootGo.transform.localPosition = viewmodelPosition;
            rootGo.transform.localEulerAngles = viewmodelRotation;
            _weaponRoot = rootGo.transform;
            _weaponBaseLocalPos = viewmodelPosition;
            _weaponBaseLocalRot = Quaternion.Euler(viewmodelRotation);

            // 槍身組(所有零件的父物件)
            var gunGo = new GameObject("Gun");
            gunGo.transform.SetParent(_weaponRoot, false);
            gunGo.transform.localPosition = Vector3.zero;
            gunGo.transform.localRotation = Quaternion.identity;

            // 主機匣(body):長方體
            MakePart("Body", PrimitiveType.Cube,
                new Vector3(0f, 0f, 0f), new Vector3(0.07f, 0.11f, 0.38f),
                Vector3.zero, _matBody, gunGo.transform);

            // 槍管(barrel):圓柱,向前延伸
            MakePart("Barrel", PrimitiveType.Cylinder,
                new Vector3(0f, 0.02f, 0.26f), new Vector3(0.025f, 0.15f, 0.025f),
                new Vector3(90f, 0f, 0f), _matBarrel, gunGo.transform);

            // 握把(grip):長方體,後下方,微傾斜
            MakePart("Grip", PrimitiveType.Cube,
                new Vector3(0f, -0.12f, -0.10f), new Vector3(0.055f, 0.14f, 0.07f),
                new Vector3(-12f, 0f, 0f), _matGrip, gunGo.transform);

            // 彈匣(magazine):握把下方
            MakePart("Magazine", PrimitiveType.Cube,
                new Vector3(0f, -0.24f, -0.08f), new Vector3(0.045f, 0.12f, 0.085f),
                new Vector3(-8f, 0f, 0f), _matMag, gunGo.transform);

            // 前準星(front sight):槍管上方前端
            MakePart("FrontSight", PrimitiveType.Cube,
                new Vector3(0f, 0.06f, 0.34f), new Vector3(0.01f, 0.03f, 0.01f),
                Vector3.zero, _matSight, gunGo.transform);

            // 後準星(rear sight):機匣上方後端
            MakePart("RearSight", PrimitiveType.Cube,
                new Vector3(0f, 0.07f, -0.14f), new Vector3(0.04f, 0.025f, 0.01f),
                Vector3.zero, _matSight, gunGo.transform);

            // 左手(left hand):握把前方
            MakePart("LeftHand", PrimitiveType.Cube,
                new Vector3(-0.02f, -0.10f, 0.04f), new Vector3(0.05f, 0.06f, 0.09f),
                new Vector3(-10f, 0f, 0f), _matHand, gunGo.transform);

            // 右手(right hand):握把後方(扳機)
            MakePart("RightHand", PrimitiveType.Cube,
                new Vector3(0.02f, -0.11f, -0.06f), new Vector3(0.05f, 0.06f, 0.08f),
                new Vector3(-10f, 0f, 0f), _matHand, gunGo.transform);

            // 槍口(muzzle tip):空 GameObject,標記槍口位置(閃光/彈道線起點)
            var muzzleGo = new GameObject("MuzzleTip");
            muzzleGo.transform.SetParent(gunGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 0.02f, 0.42f);
            _muzzleTip = muzzleGo.transform;

            // 槍口閃光面板(billboard quad,預設隱藏)
            var flashGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flashGo.name = "MuzzleFlash";
            flashGo.transform.SetParent(_muzzleTip, false);
            flashGo.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            flashGo.transform.localScale = new Vector3(0.06f, 0.06f, 1f);
            flashGo.GetComponent<Renderer>().sharedMaterial = _matMuzzle;
            DestroyCollider(flashGo);
            SetLayerRecursive(flashGo, VIEWMODEL_LAYER);
            _muzzleQuad = flashGo.GetComponent<Renderer>();
            _muzzleQuad.enabled = false;

            // 槍口閃光燈(PointLight,照亮世界幾何)
            var lightGo = new GameObject("MuzzleLight");
            lightGo.transform.SetParent(_muzzleTip, false);
            lightGo.transform.localPosition = Vector3.zero;
            _muzzleLight = lightGo.AddComponent<Light>();
            _muzzleLight.type = LightType.Point;
            _muzzleLight.color = new Color(1f, 0.9f, 0.6f);
            _muzzleLight.intensity = 0f;  // 預設關閉
            _muzzleLight.range = 8f;
            _muzzleLight.cullingMask = ~0;  // 照亮所有圖層(世界)
        }

        /// <summary>建立基本幾何零件(設定位移/縮放/旋轉/材質/圖層,移除 Collider)。</summary>
        private static GameObject MakePart(string name, PrimitiveType type, Vector3 localPos,
            Vector3 scale, Vector3 euler, Material mat, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            DestroyCollider(go);
            SetLayerRecursive(go, VIEWMODEL_LAYER);
            return go;
        }

        private static void DestroyCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform)
                SetLayerRecursive(c.gameObject, layer);
        }

        // ── 音效(程序化槍聲 + 命中提示音)──────────────────────

        private void SetupAudio()
        {
            _audio = GetComponent<AudioSource>();
            if (_audio == null)
                _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;  // 2D(非空間音效)
            _audio.playOnAwake = false;
            _audio.volume = 1f;
            // 槍聲:優先使用自訂音效(免版權 .wav/.ogg);未指派則程序化生成(零授權、無外部資源)
            _gunshotClip = customGunshotClip != null ? customGunshotClip : GenerateGunshotClip();
            _hitClip = GenerateHitMarkerClip();

            // 確保場景有 AudioListener(否則 AudioSource 無聲音輸出)。
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                gameObject.AddComponent<AudioListener>();
                Debug.Log("[FpsWeapon] 場景無 AudioListener,已於攝影機補上(確保槍聲可輸出)");
            }
        }

        /// <summary>
        /// 程序化生成槍聲(零授權、無外部資源):瞬態爆裂 + 低通噪音主體 + 55Hz 低頻撞擊,
        /// 雙段指數衰減,約 0.18 秒。峰值正規化至 0.9 避免破音。
        /// </summary>
        private static AudioClip GenerateGunshotClip()
        {
            int sampleRate = 44100;
            float duration = 0.18f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            var clip = AudioClip.Create("Gunshot", samples, 1, sampleRate, false);
            var data = new float[samples];

            float lpBody = 0f;          // 單極低通狀態(噪音主體用)
            float peak = 0.0001f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float white = Random.value * 2f - 1f;     // 白噪音 [-1,1]

                // 1. 瞬態爆裂(槍口裂聲):前 ~3ms 高振幅全頻噪音,極快衰減
                float transient = white * Mathf.Exp(-t * 320f);

                // 2. 低通噪音主體(「boom」):單極低通(截止約 800Hz),中速衰減
                lpBody += 0.12f * (white - lpBody);
                float body = lpBody * Mathf.Exp(-t * 16f);

                // 3. 低頻撞擊(55Hz sine,槍體震動)
                float thump = Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-t * 14f);

                float s = transient * 0.55f + body * 0.65f + thump * 0.50f;
                if (Mathf.Abs(s) > peak) peak = Mathf.Abs(s);
                data[i] = s;
            }

            // 峰值正規化至 0.9(避免破音)
            float norm = 0.9f / peak;
            for (int i = 0; i < samples; i++) data[i] *= norm;

            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// 程序化生成命中提示音:短促高頻「嘀」(約 1200Hz sine,0.05 秒,快衰減),
        /// 與槍聲低頻爆裂區分,提供命中回饋。峰值正規化至 0.7。
        /// </summary>
        private static AudioClip GenerateHitMarkerClip()
        {
            int sampleRate = 44100;
            float duration = 0.06f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            var clip = AudioClip.Create("HitMarker", samples, 1, sampleRate, false);
            var data = new float[samples];
            float peak = 0.0001f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                // 雙音(1200Hz + 1800Hz)快衰減,清脆「叮」
                float s = (Mathf.Sin(2f * Mathf.PI * 1200f * t) * 0.6f
                         + Mathf.Sin(2f * Mathf.PI * 1800f * t) * 0.4f)
                         * Mathf.Exp(-t * 60f);
                if (Mathf.Abs(s) > peak) peak = Mathf.Abs(s);
                data[i] = s;
            }
            float norm = 0.7f / peak;
            for (int i = 0; i < samples; i++) data[i] *= norm;
            clip.SetData(data, 0);
            return clip;
        }

        // ── 彈道線(LineRenderer,重用)──────────────────────────

        private void CreateTracer()
        {
            var tracerGo = new GameObject("Tracer");
            tracerGo.transform.SetParent(transform, false);
            _tracer = tracerGo.AddComponent<LineRenderer>();
            _tracer.positionCount = 2;
            _tracer.startWidth = 0.02f;
            _tracer.endWidth = 0.005f;
            _tracer.sharedMaterial = _matTracer;
            // LineRenderer 在世界空間(預設 layer 0),由主攝影機渲染
            _tracer.enabled = false;
        }

        // ── 射擊按鈕紋理(程序化徑向漸層)──────────────────────

        private void BuildFireButtonTextures()
        {
            _fireButtonTex = MakeRadialCircle(128, fireButtonColor, fireButtonEdgeColor, softEdge: true);
            _fireButtonGlowTex = MakeRadialCircle(128, fireButtonGlowColor, new Color(0, 0, 0, 0), softEdge: true);
        }

        /// <summary>建立徑向圓形紋理(中心→邊緣漸層,圓外透明)。供 OnGUI 射擊按鈕使用。</summary>
        private static Texture2D MakeRadialCircle(int size, Color center, Color edge, bool softEdge)
        {
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.filterMode = FilterMode.Bilinear;
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - c) / c;
                    float dy = (y + 0.5f - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);   // 0 中心,1 邊緣
                    float a;
                    if (d > 1f) a = 0f;
                    else if (softEdge && d > 0.9f) a = Mathf.Clamp01((1f - d) / 0.1f); // 邊緣柔化
                    else a = 1f;
                    Color col = Color.Lerp(center, edge, Mathf.Clamp01(d));
                    col.a *= a;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            return tex;
        }

        // ── Update / LateUpdate ─────────────────────────────────

        private void Update()
        {
            HandleInput();
            UpdateReload();
            UpdateMuzzleFlash();
            UpdateTracer();
            UpdateImpacts();
            UpdateCrosshairTarget();
            UpdateCrosshairBloom();
            UpdateViewmodelBob();
            UpdateRecoil();
        }

        /// <summary>
        /// LateUpdate:在 TouchPlayerController.Update(設定主攝影機旋轉)之後套用視模動態。
        /// sway 於此處計算以讀取當前幀的攝影機旋轉(否則可能讀到上一幀的值)。
        /// 本腳本不修改主攝影機旋轉,僅組合視模根的本地位移/旋轉 + 視模攝影機的後座傾斜。
        /// </summary>
        private void LateUpdate()
        {
            UpdateSway();
            ApplyViewmodelTransform();
        }

        // ── 輸入 ────────────────────────────────────────────────

        private void HandleInput()
        {
            if (_isMobile)
            {
                // 行動:射擊按鈕觸控判定(與 OnGUI 視覺共用同一矩形)
                _fireHeld = false;
                for (int i = 0; i < Input.touchCount; i++)
                {
                    if (FireButtonRect.Contains(Input.GetTouch(i).position))
                    {
                        _fireHeld = true;
                        break;
                    }
                }
            }
            else
            {
                // 桌面:滑鼠左鍵按住 = 自動連發
                _fireHeld = Input.GetMouseButton(0);
                // R 鍵手動裝填
                if (Input.GetKeyDown(KeyCode.R) && !_isReloading && _currentAmmo < magazineSize)
                    StartReload();
            }

            if (_fireHeld && !_isReloading && _currentAmmo > 0
                && Time.time - _lastFireTime >= fireInterval)
            {
                Shoot();
            }
        }

        // ── 射擊 ────────────────────────────────────────────────

        private void Shoot()
        {
            _lastFireTime = Time.time;
            _currentAmmo--;

            // 命中掃描:從攝影機中心向前射線(準星方向)
            Vector3 origin = _mainCam.transform.position;
            Vector3 direction = _mainCam.transform.forward;
            Ray ray = new Ray(origin, direction);
            RaycastHit hit;
            Vector3 hitPoint;
            bool didHit = Physics.Raycast(ray, out hit, range);
            if (didHit)
            {
                hitPoint = hit.point;
                SpawnImpact(hitPoint, hit.normal);
                _hitMarkerStart = Time.time;   // 命中標記動畫起點
                if (_audio != null && _hitClip != null)
                    _audio.PlayOneShot(_hitClip, hitSoundVolume);
            }
            else
            {
                hitPoint = origin + direction * range;
            }

            // 彈道線:從槍口世界位置到命中點
            Vector3 muzzleWorld = _muzzleTip.position;
            _tracer.SetPosition(0, muzzleWorld);
            _tracer.SetPosition(1, hitPoint);
            _tracer.enabled = true;
            _tracerHideTime = Time.time + tracerDuration;

            // 槍口閃光
            _muzzleFlashRemaining = muzzleFlashFrames;
            _muzzleLight.intensity = 3.5f;
            _muzzleQuad.enabled = true;
            // 隨機縮放閃光面板(增加變化感)
            float s = Random.Range(0.04f, 0.08f);
            _muzzleQuad.transform.localScale = new Vector3(s, s, 1f);

            // 槍聲(程序化生成或自訂音效)
            if (_audio != null && _gunshotClip != null)
                _audio.PlayOneShot(_gunshotClip, gunshotVolume);

            // 後座力(視模視覺):視模攝影機上傾 + 視模根後退/上抬 + 水平散布
            _recoilCamTilt += recoilCamKick;
            _recoilYaw += Random.Range(-recoilYawJitter, recoilYawJitter);
            _recoilVmPos += new Vector3(0f, recoilVmKickUp, -recoilVmKickBack);
            _recoilVmPitch += recoilVmKickPitch;

            // 準星張開
            _crosshairBloom += crosshairBloomPerShot;

            // 彈匣空了 → 自動裝填
            if (_currentAmmo <= 0 && !_isReloading)
                StartReload();
        }

        // ── 裝填 ────────────────────────────────────────────────

        private void StartReload()
        {
            _isReloading = true;
            _reloadEndTime = Time.time + reloadTime;
            Debug.Log("[FpsWeapon] 開始裝填");
        }

        private void UpdateReload()
        {
            if (_isReloading && Time.time >= _reloadEndTime)
            {
                _currentAmmo = magazineSize;
                _isReloading = false;
                Debug.Log("[FpsWeapon] 裝填完成");
            }
        }

        // ── 槍口閃光更新 ────────────────────────────────────────

        private void UpdateMuzzleFlash()
        {
            if (_muzzleFlashRemaining > 0)
            {
                _muzzleFlashRemaining--;
                if (_muzzleFlashRemaining <= 0)
                {
                    _muzzleLight.intensity = 0f;
                    _muzzleQuad.enabled = false;
                }
            }
        }

        // ── 彈道線淡出 ──────────────────────────────────────────

        private void UpdateTracer()
        {
            if (_tracer.enabled && Time.time >= _tracerHideTime)
                _tracer.enabled = false;
        }

        // ── 命中碰撞效果(v2.7.7:spark + glow + light + debris,物件池)──

        private void SpawnImpact(Vector3 pos, Vector3 normal)
        {
            // 重用已隱藏的 ImpactFX;若無則建立新的一組
            ImpactFX fx = default;
            bool found = false;
            for (int i = 0; i < _impacts.Count; i++)
            {
                if (!_impacts[i].root.gameObject.activeSelf)
                {
                    fx = _impacts[i];
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                fx = BuildImpactFX();
                _impacts.Add(fx);
                _impactHideTimes.Add(0f);
            }

            // 定位整組:置於命中點,朝向命中法線(面向玩家)
            fx.root.position = pos + normal * 0.05f;  // 略偏離表面避免 z-fight
            fx.root.rotation = Quaternion.LookRotation(normal);

            // spark/glow 重設縮放(上一輪可能被動畫縮放過)
            fx.spark.transform.localScale = new Vector3(0.08f, 0.08f, 1f);
            fx.glow.transform.localScale = new Vector3(0.22f, 0.22f, 1f);

            // 閃光燈
            fx.light.intensity = 2.5f;
            fx.light.enabled = true;

            // 碎屑:4 片,朝法線半球隨機拋飛 + 重力
            for (int i = 0; i < fx.debris.Length; i++)
            {
                fx.debris[i].localPosition = Vector3.zero;
                fx.debris[i].localScale = new Vector3(0.018f, 0.018f, 0.018f);
                // 朝法線方向 + 隨機偏角(半球內)
                Vector3 dir = (fx.root.up * 0.6f
                              + fx.root.right * Random.Range(-1f, 1f) * 0.5f
                              + fx.root.forward * Random.Range(-0.3f, 0.3f)).normalized;
                float speed = Random.Range(1.5f, 3.5f);
                fx.debrisVel[i] = dir * speed;
            }

            fx.root.gameObject.SetActive(true);

            int idx = found ? _impacts.IndexOf(fx) : _impacts.Count - 1;
            while (_impactHideTimes.Count <= idx) _impactHideTimes.Add(0f);
            _impactHideTimes[idx] = Time.time + impactDuration;
        }

        /// <summary>建立一組 ImpactFX(spark 亮白核心 + glow 橙光暈 + PointLight + 4 片碎屑)。</summary>
        private ImpactFX BuildImpactFX()
        {
            var fx = new ImpactFX
            {
                root = new GameObject("ImpactFX").transform,
                debris = new Transform[4],
                debrisVel = new Vector3[4]
            };
            fx.root.SetParent(transform, false);
            fx.root.gameObject.layer = 0;  // 世界圖層(主攝影機渲染)

            // spark:亮白核心 quad(高溫閃光)
            var sparkGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sparkGo.name = "Spark";
            DestroyCollider(sparkGo);
            sparkGo.GetComponent<Renderer>().sharedMaterial = _matSpark;
            sparkGo.transform.SetParent(fx.root, false);
            sparkGo.transform.localPosition = Vector3.zero;
            sparkGo.transform.localRotation = Quaternion.identity;
            sparkGo.transform.localScale = new Vector3(0.08f, 0.08f, 1f);
            sparkGo.layer = 0;
            fx.spark = sparkGo.GetComponent<Renderer>();

            // glow:橙色光暈 quad(較大,慢淡出)
            var glowGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glowGo.name = "Glow";
            DestroyCollider(glowGo);
            glowGo.GetComponent<Renderer>().sharedMaterial = _matGlow;
            glowGo.transform.SetParent(fx.root, false);
            glowGo.transform.localPosition = Vector3.zero;
            glowGo.transform.localRotation = Quaternion.identity;
            glowGo.transform.localScale = new Vector3(0.22f, 0.22f, 1f);
            glowGo.layer = 0;
            fx.glow = glowGo.GetComponent<Renderer>();

            // PointLight:命中點閃光燈(照亮世界幾何)
            var lightGo = new GameObject("ImpactLight");
            lightGo.transform.SetParent(fx.root, false);
            lightGo.transform.localPosition = Vector3.zero;
            fx.light = lightGo.AddComponent<Light>();
            fx.light.type = LightType.Point;
            fx.light.color = new Color(1f, 0.7f, 0.35f);
            fx.light.intensity = 0f;
            fx.light.range = 4f;
            fx.light.cullingMask = ~0;
            fx.light.enabled = false;

            // 4 片碎屑(暗橙小方塊)
            for (int i = 0; i < 4; i++)
            {
                var dGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                dGo.name = "Debris" + i;
                DestroyCollider(dGo);
                dGo.GetComponent<Renderer>().sharedMaterial = _matDebris;
                dGo.transform.SetParent(fx.root, false);
                dGo.transform.localPosition = Vector3.zero;
                dGo.transform.localScale = new Vector3(0.018f, 0.018f, 0.018f);
                dGo.layer = 0;
                fx.debris[i] = dGo.transform;
            }

            fx.root.gameObject.SetActive(false);
            return fx;
        }

        private void UpdateImpacts()
        {
            for (int i = 0; i < _impacts.Count; i++)
            {
                var fx = _impacts[i];
                if (!fx.root.gameObject.activeSelf) continue;
                if (i >= _impactHideTimes.Count) continue;

                float elapsed = Time.time - (_impactHideTimes[i] - impactDuration);
                float t = Mathf.Clamp01(elapsed / impactDuration);  // 0 → 1

                // spark:快速縮小 + 保持亮白(前 20% 最亮)
                float sparkScale = Mathf.Lerp(0.08f, 0.02f, t);
                fx.spark.transform.localScale = new Vector3(sparkScale, sparkScale, 1f);

                // glow:由 0.22 張開至 0.5 + 淡出(後段)
                float glowScale = Mathf.Lerp(0.22f, 0.5f, t);
                fx.glow.transform.localScale = new Vector3(glowScale, glowScale, 1f);
                fx.glow.material.color = new Color(1f, 0.55f, 0.18f, Mathf.Lerp(0.9f, 0f, t));

                // 閃光燈:前 15% 高強度,快速衰減
                fx.light.intensity = t < 0.15f ? Mathf.Lerp(2.5f, 0f, t / 0.15f) : 0f;

                // 碎屑:拋物運動(速度 + 重力)+ 縮減
                float dt = Time.deltaTime;
                for (int d = 0; d < fx.debris.Length; d++)
                {
                    fx.debrisVel[d].y += -9.81f * dt;  // 重力
                    fx.debris[d].position += fx.debrisVel[d] * dt;
                    // 縮減(後段消失)
                    float ds = Mathf.Lerp(0.018f, 0f, t);
                    fx.debris[d].localScale = new Vector3(ds, ds, ds);
                }

                // 到期 → 隱藏整組
                if (Time.time >= _impactHideTimes[i])
                {
                    fx.root.gameObject.SetActive(false);
                    fx.light.enabled = false;
                }
            }
        }

        // ── 準星命中偵測 ────────────────────────────────────────

        private void UpdateCrosshairTarget()
        {
            Ray ray = _mainCam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f));
            RaycastHit hit;
            _crosshairOnTarget = Physics.Raycast(ray, out hit, range)
                                 && hit.collider != null;
        }

        // ── 準星動態張開(射擊 + 移動)──────────────────────────

        private void UpdateCrosshairBloom()
        {
            // 移動量貢獻
            float speed = 0f;
            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                Vector3 v = cc.velocity;
                v.y = 0f;
                speed = v.magnitude;
            }
            float targetBloom = speed * crosshairBloomPerSpeed;
            // 射擊張開量自然衰減(指數回正)+ 移動量持續貢獻
            _crosshairBloom = Mathf.Lerp(_crosshairBloom, targetBloom,
                                         1f - Mathf.Exp(-crosshairBloomRecover * Time.deltaTime));
            float targetGap = Mathf.Clamp(crosshairGap + _crosshairBloom, crosshairGap, crosshairMaxGap);
            _crosshairGapCurrent = Mathf.Lerp(_crosshairGapCurrent, targetGap,
                                              1f - Mathf.Exp(-crosshairBloomRecover * Time.deltaTime));
        }

        // ── 視模搖晃 bob(行走 + 閒置呼吸,計算位移偏移)─────────

        private void UpdateViewmodelBob()
        {
            float speed = 0f;
            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                Vector3 v = cc.velocity;
                v.y = 0f;
                speed = v.magnitude;
            }

            if (speed > 0.5f)
                _bobPhase += Time.deltaTime * bobFrequency;
            else
                _bobPhase += Time.deltaTime * 2f;  // 閒置:慢速呼吸

            float bobY = (speed > 0.5f ? Mathf.Sin(_bobPhase) * bobAmplitude
                                        : Mathf.Sin(_bobPhase) * idleSwayAmplitude);
            float bobX = (speed > 0.5f ? Mathf.Cos(_bobPhase * 0.5f) * bobAmplitude * 0.6f
                                        : Mathf.Cos(_bobPhase) * idleSwayAmplitude * 0.5f);
            _bobOffset = new Vector3(bobX, bobY, 0f);
        }

        // ── 視角搖晃 sway(視模跟隨視角轉動,反向 lag)──────────

        private void UpdateSway()
        {
            Vector3 cur = transform.eulerAngles;
            // DeltaAngle 處理 -180~180 環繞
            float dPitch = Mathf.DeltaAngle(_prevCamEuler.x, cur.x);
            float dYaw = Mathf.DeltaAngle(_prevCamEuler.y, cur.y);
            _prevCamEuler = cur;

            // 視模本地空間:攝影機上仰(+pitch)→ 槍下傾(lag);右轉(+yaw)→ 槍左偏
            Quaternion swayTargetRot = Quaternion.Euler(-dPitch * swayRotAmount, -dYaw * swayRotAmount, 0f);
            Vector3 swayTargetPos = new Vector3(-dYaw * swayPosAmount, dPitch * swayPosAmount, 0f);

            float k = 1f - Mathf.Exp(-swaySmooth * Time.deltaTime);
            _swayRot = Quaternion.Slerp(_swayRot, swayTargetRot, k);
            _swayPos = Vector3.Lerp(_swayPos, swayTargetPos, k);
        }

        // ── 後座力衰減(視模視覺)──────────────────────────────

        private void UpdateRecoil()
        {
            float k = 1f - Mathf.Exp(-recoilRecoverSpeed * Time.deltaTime);
            _recoilCamTilt = Mathf.Lerp(_recoilCamTilt, 0f, k);
            _recoilYaw = Mathf.Lerp(_recoilYaw, 0f, k);
            _recoilVmPos = Vector3.Lerp(_recoilVmPos, Vector3.zero, k);
            _recoilVmPitch = Mathf.Lerp(_recoilVmPitch, 0f, k);
        }

        /// <summary>組合並套用視模根位移/旋轉 + 視模攝影機後座傾斜(LateUpdate 呼叫)。</summary>
        private void ApplyViewmodelTransform()
        {
            // 視模根:基準 + bob + sway 位移 + 後座位移
            _weaponRoot.localPosition = _weaponBaseLocalPos + _bobOffset + _swayPos + _recoilVmPos;
            // 視模根旋轉:基準 * sway * 後座上仰
            _weaponRoot.localRotation = _weaponBaseLocalRot * _swayRot * Quaternion.Euler(-_recoilVmPitch, 0f, 0f);

            // 視模攝影機:後座上傾 + 水平散布(本地旋轉;負 X = 上仰)
            _vmCam.transform.localRotation = Quaternion.Euler(-_recoilCamTilt, _recoilYaw, 0f);
        }

        // ── OnGUI:準星 + 命中標記 + 彈藥 HUD + 射擊按鈕(行動)──

        private void OnGUI()
        {
            DrawCrosshair();
            DrawHitMarker();
            DrawAmmoHUD();
            if (_isMobile)
                DrawFireButton();
        }

        // ── 動態準星(v2.7.7:黑色描邊確保高對比)───────────────

        private void DrawCrosshair()
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            Color c = _crosshairOnTarget ? crosshairHitColor : crosshairColor;
            float gap = _crosshairGapCurrent;
            float arm = crosshairSize;
            var tex = Texture2D.whiteTexture;
            float outline = crosshairThickness + 2f;  // 描邊比本體粗 2px

            var prevColor = GUI.color;

            // v2.7.7:先繪黑色描邊(在亮背景上確保可見),再繪本體色
            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            // 上(描邊)
            GUI.DrawTexture(new Rect(cx - outline * 0.5f, cy - gap - arm - 1f, outline, arm + 2f), tex);
            // 下
            GUI.DrawTexture(new Rect(cx - outline * 0.5f, cy + gap - 1f, outline, arm + 2f), tex);
            // 左
            GUI.DrawTexture(new Rect(cx - gap - arm - 1f, cy - outline * 0.5f, arm + 2f, outline), tex);
            // 右
            GUI.DrawTexture(new Rect(cx + gap - 1f, cy - outline * 0.5f, arm + 2f, outline), tex);

            // 本體色
            GUI.color = c;
            // 上
            GUI.DrawTexture(new Rect(cx - crosshairThickness * 0.5f,
                cy - gap - arm, crosshairThickness, arm), tex);
            // 下
            GUI.DrawTexture(new Rect(cx - crosshairThickness * 0.5f,
                cy + gap, crosshairThickness, arm), tex);
            // 左
            GUI.DrawTexture(new Rect(cx - gap - arm,
                cy - crosshairThickness * 0.5f, arm, crosshairThickness), tex);
            // 右
            GUI.DrawTexture(new Rect(cx + gap,
                cy - crosshairThickness * 0.5f, arm, crosshairThickness), tex);

            // 中心黑底圓點(確保在任何背景下可見)
            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            float dotR = crosshairThickness * 1.6f;
            GUI.DrawTexture(new Rect(cx - dotR, cy - dotR, dotR * 2f, dotR * 2f), tex);

            // 中心亮點
            GUI.color = c;
            GUI.DrawTexture(new Rect(cx - 1.5f, cy - 1.5f, 3f, 3f), tex);

            GUI.color = prevColor;
        }

        // ── 命中標記(動畫:縮放 pop + 淡出 + 黑色描邊)──────────

        private void DrawHitMarker()
        {
            float elapsed = Time.time - _hitMarkerStart;
            if (elapsed < 0f || elapsed > hitMarkerDuration) return;

            float t = elapsed / hitMarkerDuration;          // 0 → 1
            float alpha = 1f - t;                            // 淡出
            // 前 30% 時間由 pop 縮放回 1.0
            float scale = Mathf.Lerp(hitMarkerPopScale, 1f, Mathf.Clamp01(t / 0.3f));

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            float m = 9f * scale;

            var prevColor = GUI.color;

            // v2.7.7:先繪黑色描邊(較粗),再繪本體色——確保命中標記在亮背景上可見
            GUI.color = new Color(0f, 0f, 0f, 0.8f * alpha);
            DrawGUILine(new Vector2(cx - m, cy - m), new Vector2(cx - m * 0.4f, cy - m * 0.4f), 4.5f);
            DrawGUILine(new Vector2(cx + m, cy - m), new Vector2(cx + m * 0.4f, cy - m * 0.4f), 4.5f);
            DrawGUILine(new Vector2(cx - m, cy + m), new Vector2(cx - m * 0.4f, cy + m * 0.4f), 4.5f);
            DrawGUILine(new Vector2(cx + m, cy + m), new Vector2(cx + m * 0.4f, cy + m * 0.4f), 4.5f);

            // 本體(黃)
            GUI.color = new Color(hitMarkerColor.r, hitMarkerColor.g, hitMarkerColor.b, hitMarkerColor.a * alpha);
            DrawGUILine(new Vector2(cx - m, cy - m), new Vector2(cx - m * 0.4f, cy - m * 0.4f), 2.5f);
            DrawGUILine(new Vector2(cx + m, cy - m), new Vector2(cx + m * 0.4f, cy - m * 0.4f), 2.5f);
            DrawGUILine(new Vector2(cx - m, cy + m), new Vector2(cx - m * 0.4f, cy + m * 0.4f), 2.5f);
            DrawGUILine(new Vector2(cx + m, cy + m), new Vector2(cx + m * 0.4f, cy + m * 0.4f), 2.5f);
            GUI.color = prevColor;
        }

        // ── 彈藥 HUD(右下角,v2.7.7 高對比 + 行動平台 2.5× 縮放)──

        private void DrawAmmoHUD()
        {
            // v2.7.7:行動平台(iOS IPA)放大 2.5×;Unity Editor/Standalone 維持 1×。
            // 所有尺寸(面板寬高、padding、字體、進度條)統一乘以 hudScale。
            float hudScale = _isMobile ? mobileHudScale : 1f;
            float pad = fireButtonMargin * hudScale;
            float boxW = 160f * hudScale;
            float boxH = 70f * hudScale;
            float x = Screen.width - boxW - pad;
            float y = Screen.height - boxH - pad;
            var box = new Rect(x, y, boxW, boxH);

            var prevColor = GUI.color;

            // v2.7.7:深色面板 0.82 不透明(原 0.45 在亮背景下透光,文字不可讀)
            GUI.color = new Color(0.04f, 0.05f, 0.08f, 0.82f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            // 邊框(淡藍灰,增加面板定義)
            GUI.color = new Color(0.35f, 0.42f, 0.52f, 0.9f);
            DrawBorder(box, 2f * hudScale);

            bool lowAmmo = _currentAmmo <= magazineSize * lowAmmoThreshold;
            Color txtColor = _isReloading
                ? new Color(1f, 0.8f, 0.3f, 1f)
                : (lowAmmo ? new Color(1f, 0.4f, 0.4f, 1f) : Color.white);

            if (_isReloading)
            {
                // 裝填進度條
                float prog = Mathf.Clamp01((reloadTime - (_reloadEndTime - Time.time)) / reloadTime);
                var barBg = new Rect(x + 14f * hudScale, y + boxH * 0.5f - 4f * hudScale,
                                     boxW - 28f * hudScale, 8f * hudScale);
                GUI.color = new Color(0.18f, 0.18f, 0.20f, 0.95f);
                GUI.DrawTexture(barBg, Texture2D.whiteTexture);
                var barFg = new Rect(barBg.x, barBg.y, barBg.width * prog, barBg.height);
                GUI.color = new Color(1f, 0.8f, 0.3f, 1f);
                GUI.DrawTexture(barFg, Texture2D.whiteTexture);

                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(18f * hudScale), alignment = TextAnchor.UpperCenter,
                    normal = { textColor = txtColor }
                };
                DrawLabelWithShadow(new Rect(x, y + 8f * hudScale, boxW, 26f * hudScale),
                                    "裝填中", style, 1.5f * hudScale);
            }
            else
            {
                // 彈藥數字「30 / 30」(粗體 + 陰影確保高對比)
                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(32f * hudScale), fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight,
                    normal = { textColor = txtColor }
                };
                DrawLabelWithShadow(new Rect(x + 6f * hudScale, y + 8f * hudScale,
                                             boxW - 12f * hudScale, 36f * hudScale),
                                    $"{_currentAmmo} / {magazineSize}", style, 1.8f * hudScale);

                // 副標籤
                var sub = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(13f * hudScale), alignment = TextAnchor.LowerLeft,
                    normal = { textColor = new Color(0.88f, 0.90f, 0.95f, 1f) }
                };
                DrawLabelWithShadow(new Rect(x + 12f * hudScale, y + boxH - 22f * hudScale,
                                             boxW - 24f * hudScale, 18f * hudScale),
                                    "彈藥", sub, 1.2f * hudScale);
            }

            GUI.color = prevColor;
        }

        /// <summary>繪製矩形邊框(以 whiteTexture 四條邊)。</summary>
        private static void DrawBorder(Rect r, float t)
        {
            var tex = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), tex);                 // 上
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), tex);          // 下
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), tex);                // 左
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), tex);         // 右
        }

        /// <summary>繪製帶陰影的 GUI Label(陰影偏移 = scale 像素,深黑半透明)。</summary>
        private static void DrawLabelWithShadow(Rect r, string text, GUIStyle style, float shadowOffset)
        {
            var prevColor = GUI.color;
            var origColor = style.normal.textColor;
            // 陰影(黑)
            var shadowRect = new Rect(r.x + shadowOffset, r.y + shadowOffset, r.width, r.height);
            GUI.color = new Color(0f, 0f, 0f, origColor.a * 0.85f);
            style.normal.textColor = GUI.color;
            GUI.Label(shadowRect, text, style);
            // 本體
            GUI.color = prevColor;
            style.normal.textColor = origColor;
            GUI.Label(r, text, style);
        }

        // ── 射擊按鈕(行動,現代化)──────────────────────────────

        /// <summary>
        /// 計算射擊按鈕螢幕矩形。
        /// v2.7.6:預設位於左側、垂直置中(在左側移動搖桿上方),由 fireButtonOnLeft 控制;
        /// 關閉則回退至舊右下角位置。
        /// </summary>
        private Rect ComputeFireButtonRect()
        {
            // v2.7.7:行動平台(iOS IPA)放大 2.5×;Unity Editor/Standalone 維持 1×。
            float hudScale = _isMobile ? mobileHudScale : 1f;
            float size = fireButtonSize * hudScale;
            float margin = fireButtonMargin * hudScale;
            float x, y;
            if (fireButtonOnLeft)
            {
                // 左側、垂直置中(移動搖桿上方)。水平貼左邊界。
                x = margin;
                y = Screen.height * fireButtonVerticalCenter - size * 0.5f;
            }
            else
            {
                // 舊位置:右下角
                x = Screen.width - size - margin;
                y = Screen.height - size - margin;
            }
            return new Rect(x, y, size, size);
        }

        private void DrawFireButton()
        {
            var baseRect = ComputeFireButtonRect();
            FireButtonRect = baseRect;  // 每幀更新(螢幕方向/尺寸變化時同步)

            // 觸控判定(視覺用;射擊判定在 HandleInput)
            bool touched = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                if (baseRect.Contains(Input.GetTouch(i).position))
                {
                    touched = true;
                    break;
                }
            }

            // 按下縮放動畫
            float targetScale = touched ? fireButtonPressScale : 1f;
            _fireButtonScale = Mathf.Lerp(_fireButtonScale, targetScale,
                                          1f - Mathf.Exp(-fireButtonScaleSmooth * Time.deltaTime));

            // 以中心縮放
            Vector2 center = baseRect.center;
            float w = baseRect.width * _fireButtonScale;
            float h = baseRect.height * _fireButtonScale;
            var rect = new Rect(center.x - w * 0.5f, center.y - h * 0.5f, w, h);

            var prevColor = GUI.color;

            // 發光環(按下時)
            if (touched)
            {
                float glowSize = baseRect.width * 1.25f;
                var glowRect = new Rect(center.x - glowSize * 0.5f, center.y - glowSize * 0.5f, glowSize, glowSize);
                GUI.color = Color.white;
                GUI.DrawTexture(glowRect, _fireButtonGlowTex);
            }

            // 主按鈕(徑向漸層圓)
            GUI.color = Color.white;
            GUI.DrawTexture(rect, _fireButtonTex);

            // 按下時覆蓋按壓色(半透明)
            if (touched)
            {
                GUI.color = fireButtonPressedColor;
                GUI.DrawTexture(rect, _fireButtonGlowTex);  // 圓形遮罩貼圖
            }

            // 槍圖示(程序化)
            DrawGunIcon(rect, touched ? Color.white : new Color(0.85f, 0.9f, 1f, 0.95f));

            GUI.color = prevColor;
        }

        /// <summary>以 GUI 矩形繪製程序化槍械剪影(槍管+機匣+握把)。</summary>
        private static void DrawGunIcon(Rect btn, Color color)
        {
            var prevColor = GUI.color;
            GUI.color = color;
            var tex = Texture2D.whiteTexture;
            Vector2 c = btn.center;
            float w = btn.width, h = btn.height;
            float thick = w * 0.10f;

            // 槍管(水平,偏上)
            GUI.DrawTexture(new Rect(c.x - w * 0.02f, c.y - h * 0.26f, w * 0.30f, thick), tex);
            // 機匣(中央方塊)
            float bs = w * 0.18f;
            GUI.DrawTexture(new Rect(c.x - bs * 0.5f, c.y - bs * 0.5f, bs, bs), tex);
            // 握把(垂直,偏下)
            GUI.DrawTexture(new Rect(c.x - w * 0.05f, c.y + h * 0.06f, thick, h * 0.22f), tex);
            // 扳機護圈小點(裝飾)
            GUI.DrawTexture(new Rect(c.x - w * 0.02f, c.y + h * 0.04f, thick * 0.7f, thick * 0.7f), tex);

            GUI.color = prevColor;
        }

        /// <summary>OnGUI 線段(以 whiteTexture 旋轉拉伸繪製)。</summary>
        private static void DrawGUILine(Vector2 a, Vector2 b, float width)
        {
            float dx = b.x - a.x, dy = b.y - a.y;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.5f) return;
            var prevMatrix = GUI.matrix;
            float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), Texture2D.whiteTexture);
            GUI.matrix = prevMatrix;
        }
    }
}
