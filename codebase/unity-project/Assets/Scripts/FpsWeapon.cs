// FpsWeapon.cs — v2.7.0: FPS 武器系統(雙手+槍械視模 + 射擊 + 準星)
//
// 功能:
//   1. 雙手持槍視模(程序化基本幾何,掛於攝影機;獨立圖層 + 獨立攝影機,不穿模)
//   2. 射擊(命中掃描 Raycast + 槍口閃光 + 彈道線 + 命中火花 + 程序槍聲)
//   3. 準星(螢幕中央十字準星,命中目標時變色;命中標記)
//
// 輸入:
//   桌面(Editor/Standalone):滑鼠左鍵射擊
//   行動(iPhone):右下角射擊按鈕(OnGUI,觸控可點;與右側視角搖桿互不干擾)
//
// 架構:
//   - 主攝影機(FPS 玩家)剔除 Viewmodel 圖層(8),僅渲染世界。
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
    /// FPS 武器:雙手持槍視模 + 射擊 + 準星。掛於攝影機。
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
        [Tooltip("最大射程(m)。命中掃描 Raycast 距離")]
        public float range = 300f;
        [Tooltip("槍口閃光持續幀數")]
        public int muzzleFlashFrames = 2;
        [Tooltip("彈道線持續時間(秒)")]
        public float tracerDuration = 0.05f;
        [Tooltip("命中火花持續時間(秒)")]
        public float impactDuration = 0.25f;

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

        // ── 準星設定 ──
        [Header("準星")]
        public float crosshairSize = 18f;       // 單臂長度(像素)
        public float crosshairGap = 5f;         // 中心間隙(像素)
        public float crosshairThickness = 3f;   // 線寬(像素)
        public Color crosshairColor = new Color(0.8f, 1f, 0.8f, 0.95f);
        public Color crosshairHitColor = new Color(1f, 0.35f, 0.35f, 0.98f);

        // ── 射擊按鈕(行動)──
        [Header("射擊按鈕(行動)")]
        public float fireButtonSize = 90f;
        public float fireButtonMargin = 20f;

        /// <summary>射擊按鈕螢幕矩形(供 TouchPlayerController 排除該區域觸控)。</summary>
        public static Rect FireButtonRect = Rect.zero;

        // ── 音效 ──
        [Header("音效(v2.7.4)")]
        [Tooltip("槍聲音效(選填)。指派免版權 .wav/.ogg 後使用該音效;留空=程序化生成(零授權、無外部資源)")]
        public AudioClip customGunshotClip;
        [Tooltip("槍聲播放音量(0–1)。iPhone 外放建議 0.85–1.0")]
        [Range(0f, 1f)]
        public float gunshotVolume = 0.9f;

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

        // 命中火花(物件池)
        private readonly List<Transform> _impacts = new List<Transform>();
        private readonly List<float> _impactHideTimes = new List<float>();

        // 準星命中偵測
        private bool _crosshairOnTarget;

        // 命中標記(短暫顯示 X)
        private float _hitMarkerUntil;

        // 音效
        private AudioSource _audio;
        private AudioClip _gunshotClip;

        // 材質快取(程序化建立,不需外部資源)
        private Material _matBody, _matBarrel, _matGrip, _matMag, _matSight, _matHand, _matMuzzle, _matTracer, _matImpact;

        // 行走搖晃(由 TouchPlayerController 輸入驅動;無直接引用,用移動速度推估)
        private Vector3 _weaponBaseLocalPos;
        private float _bobPhase;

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

            Debug.Log("[FpsWeapon] 初始化完成:視模攝影機+槍械+準星+射擊 已就緒");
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

            // 槍口閃光燈(場景級,照亮附近世界幾何)
            // 注意:此燈在 Viewmodel 圖層,不會被主攝影機渲染;但燈的照射範圍影響所有圖層。
            // 為了讓閃光照亮世界(主攝影機可見),燈的 cullingMask 應包含世界圖層。
        }

        // ── 材質建立(Unlit/Color,無需光照,不受 shader stripping 影響)──

        private void CreateMaterials()
        {
            // Unlit/Color 為內建著色器,永遠可用(不需 BuildIOS Always Included Shaders)
            var unlit = Shader.Find("Unlit/Color");

            _matBody   = NewMat(unlit, new Color(0.22f, 0.22f, 0.24f));  // 深灰
            _matBarrel = NewMat(unlit, new Color(0.16f, 0.16f, 0.18f));  // 更深灰
            _matGrip   = NewMat(unlit, new Color(0.18f, 0.14f, 0.10f));  // 深棕
            _matMag    = NewMat(unlit, new Color(0.12f, 0.12f, 0.14f));  // 近黑
            _matSight  = NewMat(unlit, new Color(0.05f, 0.05f, 0.05f));  // 黑
            _matHand   = NewMat(unlit, new Color(0.82f, 0.68f, 0.55f));  // 膚色
            _matMuzzle = NewMat(unlit, new Color(1f, 0.92f, 0.55f));     // 亮黃(槍口閃光)
            _matTracer = NewMat(unlit, new Color(1f, 0.85f, 0.3f));      // 黃(彈道線)
            _matImpact = NewMat(unlit, new Color(1f, 0.7f, 0.2f));       // 橙(命中火花)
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

            // 槍口閃光面板( billboard quad,預設隱藏)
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

        // ── 音效(程序化槍聲:瞬態爆裂 + 低通噪音體 + 低頻撞擊)──────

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
            _audio.clip = _gunshotClip;

            // v2.7.4: 確保場景有 AudioListener(否則 AudioSource 無聲音輸出)。
            // 場景若未預掛(SetupScene 未加),於攝影機補上。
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

        // ── Update ──────────────────────────────────────────────

        private void Update()
        {
            HandleInput();
            UpdateMuzzleFlash();
            UpdateTracer();
            UpdateImpacts();
            UpdateCrosshairTarget();
            UpdateViewmodelBob();
        }

        // ── 輸入 ────────────────────────────────────────────────

        private void HandleInput()
        {
            // 桌面:滑鼠左鍵按住 = 自動連發
            if (!_isMobile)
            {
                _fireHeld = Input.GetMouseButton(0);
            }
            // 行動:射擊按鈕在 OnGUI 處理,設定 _fireHeld

            if (_fireHeld && Time.time - _lastFireTime >= fireInterval)
            {
                Shoot();
            }
        }

        // ── 射擊 ────────────────────────────────────────────────

        private void Shoot()
        {
            _lastFireTime = Time.time;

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
                _hitMarkerUntil = Time.time + 0.15f;
                Debug.Log($"[FpsWeapon] 射擊命中: {hit.collider.gameObject.name} @ {hitPoint} (dist={hit.distance:F1}m)");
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

        // ── 命中火花(物件池)──────────────────────────────────

        private void SpawnImpact(Vector3 pos, Vector3 normal)
        {
            // 重用已隱藏的火花;若無則建立
            Transform spark = null;
            for (int i = 0; i < _impacts.Count; i++)
            {
                if (!_impacts[i].gameObject.activeSelf)
                {
                    spark = _impacts[i];
                    break;
                }
            }
            if (spark == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "Impact";
                DestroyCollider(go);
                go.GetComponent<Renderer>().sharedMaterial = _matImpact;
                go.transform.SetParent(transform, false);
                go.layer = 0;  // 世界圖層(主攝影機渲染)
                spark = go.transform;
                _impacts.Add(spark);
                _impactHideTimes.Add(0f);
                // 維護平行 list 長度
            }

            spark.position = pos + normal * 0.02f;  // 略偏離表面避免 z-fight
            spark.rotation = Quaternion.LookRotation(normal);  // 面向命中法線(朝向玩家)
            spark.localScale = new Vector3(0.05f, 0.05f, 1f);
            spark.gameObject.SetActive(true);

            // 記錄此火花的隱藏時間(以 index 對應)
            int idx = _impacts.IndexOf(spark);
            if (idx >= 0 && idx < _impactHideTimes.Count)
                _impactHideTimes[idx] = Time.time + impactDuration;
            else
            {
                // 長度不同步:補上
                while (_impactHideTimes.Count < _impacts.Count) _impactHideTimes.Add(0f);
                if (idx >= 0 && idx < _impactHideTimes.Count)
                    _impactHideTimes[idx] = Time.time + impactDuration;
            }
        }

        private void UpdateImpacts()
        {
            for (int i = 0; i < _impacts.Count; i++)
            {
                if (_impacts[i].gameObject.activeSelf && i < _impactHideTimes.Count
                    && Time.time >= _impactHideTimes[i])
                {
                    _impacts[i].gameObject.SetActive(false);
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

        // ── 視模搖晃(行走 bob + 閒置呼吸)─────────────────────

        private void UpdateViewmodelBob()
        {
            // 用 CharacterController 速度推估移動量(若有);否則用水平輸入
            float speed = 0f;
            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                Vector3 v = cc.velocity;
                v.y = 0f;
                speed = v.magnitude;
            }

            if (speed > 0.5f)
            {
                _bobPhase += Time.deltaTime * bobFrequency;
            }
            else
            {
                // 閒置:慢速呼吸
                _bobPhase += Time.deltaTime * 2f;
            }

            float bobY = (speed > 0.5f ? Mathf.Sin(_bobPhase) * bobAmplitude
                                        : Mathf.Sin(_bobPhase) * idleSwayAmplitude);
            float bobX = (speed > 0.5f ? Mathf.Cos(_bobPhase * 0.5f) * bobAmplitude * 0.6f
                                        : Mathf.Cos(_bobPhase) * idleSwayAmplitude * 0.5f);
            _weaponRoot.localPosition = _weaponBaseLocalPos + new Vector3(bobX, bobY, 0f);
        }

        // ── OnGUI:準星 + 射擊按鈕(行動)──────────────────────

        private void OnGUI()
        {
            DrawCrosshair();
            if (_isMobile)
                DrawFireButton();
        }

        private void DrawCrosshair()
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            Color c = _crosshairOnTarget ? crosshairHitColor : crosshairColor;

            var prevColor = GUI.color;
            GUI.color = c;
            var tex = Texture2D.whiteTexture;

            // 上
            GUI.DrawTexture(new Rect(cx - crosshairThickness * 0.5f,
                cy - crosshairGap - crosshairSize, crosshairThickness, crosshairSize), tex);
            // 下
            GUI.DrawTexture(new Rect(cx - crosshairThickness * 0.5f,
                cy + crosshairGap, crosshairThickness, crosshairSize), tex);
            // 左
            GUI.DrawTexture(new Rect(cx - crosshairGap - crosshairSize,
                cy - crosshairThickness * 0.5f, crosshairSize, crosshairThickness), tex);
            // 右
            GUI.DrawTexture(new Rect(cx + crosshairGap,
                cy - crosshairThickness * 0.5f, crosshairSize, crosshairThickness), tex);

            // 中心黑底圓點(確保在任何背景下可見)
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            float dotR = crosshairThickness * 1.5f;
            GUI.DrawTexture(new Rect(cx - dotR, cy - dotR, dotR * 2f, dotR * 2f), tex);

            // 中心亮點
            GUI.color = c;
            GUI.DrawTexture(new Rect(cx - 1.5f, cy - 1.5f, 3f, 3f), tex);

            // 命中標記(X,短暫顯示)
            if (Time.time < _hitMarkerUntil)
            {
                GUI.color = new Color(1f, 0.3f, 0.3f, 0.95f);
                float m = 8f;
                // 兩條對角線
                DrawGUILine(new Vector2(cx - m, cy - m), new Vector2(cx + m, cy + m), 2f);
                DrawGUILine(new Vector2(cx - m, cy + m), new Vector2(cx + m, cy - m), 2f);
            }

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

        // ── 射擊按鈕(行動)──────────────────────────────────────

        private void DrawFireButton()
        {
            float size = fireButtonSize;
            float margin = fireButtonMargin;
            // 右下角(齒輪按鈕在右上,不衝突)
            float x = Screen.width - size - margin;
            float y = Screen.height - size - margin;
            var rect = new Rect(x, y, size, size);
            FireButtonRect = rect;

            // 觸控判定:手指在此區域內按下 = 射擊
            bool touched = false;
            foreach (Touch t in Input.touches)
            {
                if (rect.Contains(t.position))
                {
                    touched = true;
                    break;
                }
            }
            _fireHeld = touched;

            // 繪製按鈕(半透明圓形 + 槍圖示文字)
            var prevColor = GUI.color;
            GUI.color = touched
                ? new Color(1f, 0.5f, 0.3f, 0.7f)
                : new Color(0.4f, 0.5f, 0.6f, 0.5f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prevColor;

            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(size * 0.28f),
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            GUI.Label(rect, "射擊", style);
        }
    }
}
