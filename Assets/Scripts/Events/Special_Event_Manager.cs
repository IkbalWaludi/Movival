using System.Collections.Generic;
using UnityEngine;

/// <summary>Jenis special event di sebuah ruangan.</summary>
public enum Special_Event_Type { None = 0, Shop = 1, Giant = 2 }

/// <summary>
/// Special Events (v3.5.28): pengundi event + pengatur siklus hidupnya. Tempel di satu GameObject kosong di scene
/// (komponen Giant_Zombie_Event, Secret_Shop_Event, dan Secret_Shop_UI ikut ditambahkan otomatis).
///
/// Undian:
/// - Hanya di ruangan kelipatan Every N Rooms (nomor = Island_Room_Manager.RoomInfo.number, urutan kunjungan pertama).
/// - Peluang awal Base Chance Percent. Kalau gagal, peluang kunjungan undian berikutnya naik Chance Increment Percent
///   (maks 100). Kalau event muncul, peluang kembali ke Base. Event boleh muncul berkali-kali dalam satu run.
/// - Satu run = satu pemuatan scene, jadi counter dan peluang reset sendiri karena komponen ini ikut dimuat ulang.
/// - Setelah event dipicu, jenisnya diundi dengan bobot Shop Weight Percent / Giant Weight Percent (dinormalkan
///   seperti persentase di Crate_Loot).
/// - RNG: System.Random dari Island_Room_Manager.MakeRng(room, salt), BUKAN UnityEngine.Random. Hasil undian jadi
///   deterministik per seed run + nomor ruangan dan tidak bergeser oleh pemakaian UnityEngine.Random lain (loot, variasi speed).
///
/// Hasil undian di-memo per nomor ruangan (revisit tidak mengundi ulang dan tidak mengonsumsi peluang).
/// - Giant: muncul sampai dikalahkan. Setelah itu ruangan itu jadi ruangan normal.
/// - Shop: tetap ada tiap kali ruangan dimasuki.
///
/// Spawner bertanya lewat API statis di awal OnRoomEntered. Undian dilakukan secara lazy oleh pemanggil pertama,
/// jadi urutan subscribe event tidak berpengaruh:
/// - BlocksSpawns(room)  : ruangan Giant (zombie DAN crate biasa tidak diisi). Dipakai Crate_Spawner.
/// - BlocksZombies(room) : ruangan Giant ATAU Shop (zombie biasa tidak diisi). Dipakai Zombie_Spawner (v3.5.29).
///   Ruangan Shop tetap punya crate biasa.
///
/// Musik (v3.5.29): Normal / Ship Event / Giant lewat Audio_Manager.PlayMusic (crossfade). Musik dipilih tiap
/// ruangan dimasuki. Giant dikalahkan = kembali ke musik normal. Slot kosong = jatuh ke musik normal;
/// Normal Music kosong = pakai Audio_Manager.startMusic.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Giant_Zombie_Event))]
[RequireComponent(typeof(Secret_Shop_Event))]
[RequireComponent(typeof(Secret_Shop_UI))]
public class Special_Event_Manager : MonoBehaviour
{
    public static Special_Event_Manager Instance { get; private set; }

    // Salt untuk Island_Room_Manager.MakeRng (1 = crate, 2 = zombie sudah dipakai spawner).
    public const int SaltRoll = 3;
    public const int SaltGiantPos = 4;
    public const int SaltGiantCrates = 5;
    public const int SaltShipPos = 6;
    public const int SaltShopStock = 7;

    [Header("Undian")]
    [Tooltip("Undian hanya di ruangan kelipatan angka ini (nomor ruangan = urutan kunjungan pertama, sama dengan label ISLAND n).")]
    [Min(1)] public int everyNRooms = 3;
    [Tooltip("Peluang awal event muncul (%). Kembali ke nilai ini setelah event muncul.")]
    [Range(0f, 100f)] public float baseChancePercent = 20f;
    [Tooltip("Tambahan peluang (%) tiap undian yang gagal. Dibatasi 100.")]
    [Range(0f, 100f)] public float chanceIncrementPercent = 5f;

    [Header("Jenis Event (bobot, otomatis dinormalkan)")]
    [Range(0f, 100f)] public float shopWeightPercent = 50f;
    [Range(0f, 100f)] public float giantWeightPercent = 50f;

    [Header("Musik (v3.5.29)")]
    [Tooltip("Musik ruangan biasa. Kosong = pakai Audio_Manager.startMusic. Kalau diisi, kosongkan Start Music di Audio_Manager supaya tidak dobel.")]
    public AudioClip normalMusic;
    [Tooltip("Musik ruangan Secret Shop (kapal). Kosong = tetap musik normal.")]
    public AudioClip shipEventMusic;
    [Tooltip("Musik ruangan Giant Zombie. Kosong = tetap musik normal. Kembali ke musik normal setelah giant dikalahkan.")]
    public AudioClip giantMusic;
    [Tooltip("Lama crossfade antar musik (detik).")]
    [Min(0f)] public float musicFadeTime = 1.5f;

    [Header("Debug")]
    [Tooltip("None = undian normal. Shop / Giant = SEMUA ruangan baru (termasuk ruangan pertama) langsung jadi event itu, tanpa menunggu kelipatan N. Tidak mengubah peluang.")]
    public Special_Event_Type forceEvent = Special_Event_Type.None;
    [Tooltip("Tulis hasil tiap undian ke Console.")]
    public bool logRolls = true;

    /// <summary>Peluang undian berikutnya (%), untuk debug / UI.</summary>
    public float CurrentChancePercent { get { return currentChance; } }

    /// <summary>Event yang sedang berjalan di ruangan yang tampil sekarang.</summary>
    public Special_Event_Type ActiveEvent { get; private set; }

    class RoomState
    {
        public Special_Event_Type type;
        public bool giantDefeated;
    }

    readonly Dictionary<int, RoomState> states = new Dictionary<int, RoomState>();

    Island_Room_Manager roomMgr;
    Giant_Zombie_Event giant;
    Secret_Shop_Event shop;
    float currentChance;
    int activeRoomNumber = -1;

    // ===================== API STATIS (dipakai spawner) =====================

    /// <summary>True kalau ruangan ini event Giant yang belum dikalahkan: spawner biasa (zombie dan crate) tidak boleh mengisinya.</summary>
    public static bool BlocksSpawns(Island_Room_Manager.RoomInfo room)
    {
        if (Instance == null) return false;
        RoomState s = Instance.GetState(room);
        return s.type == Special_Event_Type.Giant && !s.giantDefeated;
    }

    /// <summary>
    /// v3.5.29: True kalau zombie biasa tidak boleh muncul di ruangan ini: ruangan Giant (belum dikalahkan)
    /// atau ruangan Secret Shop. Crate biasa di ruangan Shop tetap muncul (Crate_Spawner memakai BlocksSpawns).
    /// </summary>
    public static bool BlocksZombies(Island_Room_Manager.RoomInfo room)
    {
        if (Instance == null) return false;
        RoomState s = Instance.GetState(room);
        if (s.type == Special_Event_Type.Shop) return true;
        return s.type == Special_Event_Type.Giant && !s.giantDefeated;
    }

    /// <summary>Jenis event ruangan ini (None kalau tidak ada manager).</summary>
    public static Special_Event_Type EventFor(Island_Room_Manager.RoomInfo room)
    {
        if (Instance == null) return Special_Event_Type.None;
        return Instance.GetState(room).type;
    }

    // ===================== UNITY =====================

    void OnValidate()
    {
        if (everyNRooms < 1) everyNRooms = 1;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        currentChance = baseChancePercent;
        giant = GetComponent<Giant_Zombie_Event>();
        shop = GetComponent<Secret_Shop_Event>();
    }

    void Start()
    {
        roomMgr = Island_Room_Manager.Instance;
        if (roomMgr == null)
        {
            Debug.LogWarning("[Special_Event_Manager] Island_Room_Manager tidak ditemukan. Special event hanya jalan di mode ROOM.", this);
            return;
        }

        roomMgr.RoomEntered += OnRoomEntered;
        roomMgr.RoomLeaving += OnRoomLeaving;

        // Kalau room pertama sudah aktif sebelum manager ini berlangganan.
        if (roomMgr.HasRoom) OnRoomEntered(roomMgr.Current);
    }

    void OnDestroy()
    {
        if (roomMgr != null)
        {
            roomMgr.RoomEntered -= OnRoomEntered;
            roomMgr.RoomLeaving -= OnRoomLeaving;
        }
        EndEvents();
        if (Instance == this) Instance = null;
    }

    // ===================== EVENT ROOM =====================

    void OnRoomEntered(Island_Room_Manager.RoomInfo room)
    {
        if (activeRoomNumber == room.number) return;   // sudah dimulai (catch-up di Start + event)
        activeRoomNumber = room.number;

        EndEvents();   // jaga-jaga kalau RoomLeaving terlewat
        BeginEvent(room, GetState(room));
    }

    void OnRoomLeaving(Island_Room_Manager.RoomInfo room)
    {
        // Musik tidak diubah di sini: ruangan berikutnya memilih musiknya sendiri saat dimasuki.
        EndEvents();
        activeRoomNumber = -1;
    }

    void BeginEvent(Island_Room_Manager.RoomInfo room, RoomState st)
    {
        ActiveEvent = Special_Event_Type.None;

        switch (st.type)
        {
            case Special_Event_Type.Giant:
                if (!st.giantDefeated && giant != null)
                {
                    int number = room.number;
                    if (giant.Begin(room, () => OnGiantDefeated(number))) ActiveEvent = Special_Event_Type.Giant;
                }
                break;

            case Special_Event_Type.Shop:
                if (shop != null && shop.Begin(room)) ActiveEvent = Special_Event_Type.Shop;
                break;
        }

        ApplyMusic(ActiveEvent);
    }

    void EndEvents()
    {
        if (giant != null) giant.End();
        if (shop != null) shop.End();
        ActiveEvent = Special_Event_Type.None;
    }

    void OnGiantDefeated(int roomNumber)
    {
        RoomState st;
        if (states.TryGetValue(roomNumber, out st)) st.giantDefeated = true;
        if (logRolls) Debug.Log("[Special_Event_Manager] ISLAND " + roomNumber + ": Giant Zombie dikalahkan. Ruangan ini jadi normal di kunjungan berikutnya.", this);

        // Giant mati: kembali ke musik normal (callback ini dibatalkan kalau ruangan sudah ditinggalkan).
        ApplyMusic(Special_Event_Type.None);
    }

    // ===================== MUSIK =====================

    /// <summary>Putar musik sesuai event yang sedang berjalan. Slot kosong jatuh ke musik normal; kalau semuanya kosong, musik tidak diubah.</summary>
    void ApplyMusic(Special_Event_Type playing)
    {
        Audio_Manager am = Audio_Manager.Instance;
        if (am == null) return;

        AudioClip clip = normalMusic != null ? normalMusic : am.startMusic;

        if (playing == Special_Event_Type.Shop && shipEventMusic != null) clip = shipEventMusic;
        else if (playing == Special_Event_Type.Giant && giantMusic != null) clip = giantMusic;

        if (clip != null) am.PlayMusic(clip, musicFadeTime);
    }

    // ===================== UNDIAN =====================

    RoomState GetState(Island_Room_Manager.RoomInfo room)
    {
        RoomState st;
        if (states.TryGetValue(room.number, out st)) return st;

        st = new RoomState();
        st.type = Roll(room);
        states[room.number] = st;
        return st;
    }

    Special_Event_Type Roll(Island_Room_Manager.RoomInfo room)
    {
        if (forceEvent != Special_Event_Type.None)
        {
            if (logRolls) Debug.Log("[Special_Event_Manager] ISLAND " + room.number + ": Force Event = " + forceEvent + ".", this);
            return forceEvent;
        }

        if (room.number % Mathf.Max(1, everyNRooms) != 0) return Special_Event_Type.None;

        float chance = Mathf.Clamp(currentChance, 0f, 100f);
        System.Random rng = Island_Room_Manager.MakeRng(room, SaltRoll);

        bool hit = rng.NextDouble() * 100.0 < chance;
        if (!hit)
        {
            currentChance = Mathf.Min(100f, currentChance + chanceIncrementPercent);
            if (logRolls) Debug.Log("[Special_Event_Manager] ISLAND " + room.number + ": undian " + chance.ToString("0.#") + "% gagal, peluang berikutnya " + currentChance.ToString("0.#") + "%.", this);
            return Special_Event_Type.None;
        }

        currentChance = baseChancePercent;

        // Jenis event: bobot dinormalkan, total 0 = pembagian rata (sama seperti Crate_Loot / Ground_Generator).
        float shopW = Mathf.Max(0f, shopWeightPercent);
        float giantW = Mathf.Max(0f, giantWeightPercent);
        float total = shopW + giantW;
        if (total <= 0.0001f) { shopW = giantW = 1f; total = 2f; }

        Special_Event_Type type = rng.NextDouble() * total < shopW ? Special_Event_Type.Shop : Special_Event_Type.Giant;
        if (logRolls) Debug.Log("[Special_Event_Manager] ISLAND " + room.number + ": undian " + chance.ToString("0.#") + "% BERHASIL -> " + type + ". Peluang kembali ke " + currentChance.ToString("0.#") + "%.", this);
        return type;
    }

    // ===================== DEBUG =====================

    [ContextMenu("Test: Giant Zombie di ruangan ini")]
    void TestGiantHere() { ForceHere(Special_Event_Type.Giant); }

    [ContextMenu("Test: Secret Shop di ruangan ini")]
    void TestShopHere() { ForceHere(Special_Event_Type.Shop); }

    [ContextMenu("Test: hentikan event di ruangan ini")]
    void TestStopHere()
    {
        EndEvents();
        RoomState st;
        if (roomMgr != null && roomMgr.HasRoom && states.TryGetValue(roomMgr.Current.number, out st)) st.type = Special_Event_Type.None;
        ApplyMusic(Special_Event_Type.None);
    }

    /// <summary>Paksa event di ruangan yang sedang tampil sekarang (tanpa menunggu kelipatan N). Hanya saat Play.</summary>
    void ForceHere(Special_Event_Type type)
    {
        if (!Application.isPlaying || roomMgr == null || !roomMgr.HasRoom || roomMgr.IsTransitioning)
        {
            Debug.LogWarning("[Special_Event_Manager] Test hanya bisa saat Play dan ruangan sedang tampil.", this);
            return;
        }

        Island_Room_Manager.RoomInfo room = roomMgr.Current;
        EndEvents();

        RoomState st = GetState(room);
        st.type = type;
        st.giantDefeated = false;

        // Ruangan sudah diisi spawner biasa; bersihkan dulu supaya sama seperti ruangan event asli.
        // Giant: zombie + crate. Shop: zombie saja (crate biasa tetap ada).
        Zombie_Spawner zs = FindFirstObjectByType<Zombie_Spawner>();
        if (zs != null) zs.ClearAll();
        if (type == Special_Event_Type.Giant)
        {
            Crate_Spawner cs = FindFirstObjectByType<Crate_Spawner>();
            if (cs != null) cs.ClearAll();
        }

        activeRoomNumber = room.number;
        BeginEvent(room, st);
    }
}