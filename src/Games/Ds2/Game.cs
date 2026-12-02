using System.Runtime.InteropServices;

namespace DynamicKeyPrompts;

/// Addresses in DarkSoulsII.exe (RVAs; ASLR is on). The values are those of 1.0.3, Steam build
/// 9527516; any other build (e.g. the Japanese depot's exe) gets them from byte signatures.
static class Rva
{
    public const uint KnownTimeDateStamp = 0x6322EF1D;

    /// const wchar_t* GetMessage(int category, int id) — every FMG text lookup goes through here.
    public static uint GetMessage { get; private set; } = 0x503620;
    public static readonly byte[] GetMessagePrologue = [0x48, 0x89, 0x6C, 0x24, 0x18, 0x48, 0x89, 0x74, 0x24, 0x20, 0x41, 0x56];

    /// const wchar_t* FmgLookupById(Fmg* fmg, uint id) — binary search; GetMessage ends here.
    public static uint FmgLookupById { get; private set; } = 0x503410;
    public static readonly byte[] FmgLookupByIdPrologue = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x7C, 0x24, 0x10];

    /// const wchar_t* FmgLookupByIndex(Fmg* fmg, int index) — n-th string; used via RVA 0x503740.
    public static uint FmgLookupByIndex { get; private set; } = 0x5034E0;
    public static readonly byte[] FmgLookupByIndexPrologue = [0x40, 0x56, 0x8B, 0xF2, 0x4C, 0x8B, 0xD9];

    /// MsgRepository* — 27 categories; Fmg* of category c at +0x1D8 + c * 0x20.
    public static uint MsgRepository { get; private set; } = 0x1616CB0;

    /// MsgRef* KeyBindingRow_GetKeyName(Row* row, MsgRef* out) — Key Bindings screen, row.keyIndex -> key name.
    public static uint KeyBindingRowKeyName { get; private set; } = 0x84050;
    public static readonly byte[] KeyBindingRowKeyNamePrologue = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20];

    /// Key table: 0x58 entries × 0x1C { MsgRef us, de, fr; int code }.
    public static uint KeyTable { get; private set; } = 0x160CA80;
    public const int KeyTableCount = 0x58, KeyTableStride = 0x1C;

    /// Action table: 0x2F entries × 0x10 { MsgRef name; int gameInput; int menuInput }.
    public static uint ActionTable { get; private set; } = 0x160C790;
    public const int ActionTableCount = 0x2F, ActionTableStride = 0x10;

    public static uint InputManager { get; private set; } = 0x16751F8;
    public const uint GameManager = 0x16148F0; // known build only (test code)

    // ---- signatures (built from 1.0.3; operands that hold addresses are wildcards)

    const string GetMessageSig = "48 89 6C 24 ? 48 89 74 24 ? 41 56 48 83 EC 20 48 8B 35 ? ? ? ? 8B EA 4C 63 F1 48 85 F6 75 ? 48 8D 05 ? ? ? ? 48 8B 6C 24 ? 48 8B 74 24 ? 48 83 C4 20 41 5E C3 48 89 5C 24 ? 48 8D 5E";
    const string FmgLookupByIdSig = "48 89 5C 24 ? 48 89 7C 24 ? 33 DB 44 8B DA 48 8B F9 48 85 C9 75 ? 33 C0 48 8B 5C 24 ? 48 8B 7C 24 ? C3 44 8B 41 ? 44 8B CB 41 FF C8 3B 51";
    const string FmgLookupByIndexSig = "40 56 8B F2 4C 8B D9 48 85 C9 75 ? 33 C0 5E C3 48 89 5C 24 ? 48 89 6C 24 ? 8B 69 ? 45 33 C0 48 89 7C 24 ? 4C 89 74 24 ? 41 8B F8 85 ED 74";
    const string KeyBindingRowKeyNameSig = "48 89 5C 24 ? 57 48 83 EC 20 48 8B DA 48 8B F9 E8 ? ? ? ? 85 C0 0F 84 ? ? ? ? FF C8 74 ? FF C8 74 ? 45 33 C0 33 D2 48 8B CB E8 ? ? ? ? 48 8B C3 48 8B 5C 24 ? 48 83 C4 20 5F C3 8B 0F 48 8D 05 ? ? ? ? 83 F9 58 73 ? 8B D1";
    const string ActionTableSig = "48 8D 0D ? ? ? ? 48 C1 E0 04 48 03 C8 48 8B 01"; // lea rcx, ActionTable
    const string InputManagerSig = "48 8B 05 ? ? ? ? 48 8B 48 ? E8 ? ? ? ? 48 8B 0D ? ? ? ? 48 8B 49 ? 66 0F 6E F0 0F 5B F6 E8 ? ? ? ? C7 83 ? ? ? ? ? ? ? ? C7 83 ? ? ? ? ? ? ? ? 66 0F 6E C0 0F 5B C0"; // mov rax, InputManager

    /// Keeps the built-in addresses for the known build; otherwise finds them by signature.
    /// With verify = true the signatures are also checked on the known build (diagnostics).
    /// False if the game is not supported.
    public static bool Resolve(nint module, bool verify)
    {
        uint ts = Native.TimeDateStamp(module);
        bool known = ts == KnownTimeDateStamp;
        if (known && !verify) return true;
        if (!known) Loader.Log($"core: DarkSoulsII.exe timestamp {ts:X8} is not the Steam build {KnownTimeDateStamp:X8} - searching addresses by signature");

        uint Rel(nint a) => a == 0 ? 0 : (uint)(a - module);
        uint Fn(string name, string sig) => Rel(new Signature(name, sig).FindUnique(module));
        uint Data(string name, string sig, int at)
        {
            nint hit = new Signature(name, sig).FindUnique(module);
            return hit == 0 ? 0 : Rel(Signature.RipTarget(hit + at, 3, 7));
        }

        (string name, uint current, uint found)[] r =
        [
            ("GetMessage", GetMessage, Fn("GetMessage", GetMessageSig)),
            ("MsgRepository", MsgRepository, Data("MsgRepository", GetMessageSig, 0x10)),
            ("FmgLookupById", FmgLookupById, Fn("FmgLookupById", FmgLookupByIdSig)),
            ("FmgLookupByIndex", FmgLookupByIndex, Fn("FmgLookupByIndex", FmgLookupByIndexSig)),
            ("KeyBindingRowKeyName", KeyBindingRowKeyName, Fn("KeyBindingRowKeyName", KeyBindingRowKeyNameSig)),
            ("KeyTable", KeyTable, Data("KeyTable", KeyBindingRowKeyNameSig, 0x42)),
            ("ActionTable", ActionTable, Data("ActionTable", ActionTableSig, 0)),
            ("InputManager", InputManager, Data("InputManager", InputManagerSig, 0)),
        ];
        Loader.Log("core: signatures: " + string.Join(", ", r.Select(x => $"{x.name}={x.found:X}" + (known && x.found != x.current ? $" (expected {x.current:X})" : ""))));
        if (known) return true;

        // Everything the mod needs must be found; KeyBindingRowKeyName is only used by diagnostics.
        var missing = r.Where(x => x.found == 0 && x.name != "KeyBindingRowKeyName").Select(x => x.name).ToArray();
        if (missing.Length > 0)
        {
            Loader.Log($"core: unsupported DarkSoulsII.exe (timestamp {ts:X8}): not found {string.Join(", ", missing)} - disabled");
            return false;
        }
        GetMessage = r[0].found; MsgRepository = r[1].found; FmgLookupById = r[2].found; FmgLookupByIndex = r[3].found;
        KeyBindingRowKeyName = r[4].found; KeyTable = r[5].found; ActionTable = r[6].found; InputManager = r[7].found;
        return true;
    }
}

/// FMG message categories (index into MsgRepository), same order as the file names in the exe.
enum MsgCategory
{
    Common = 0, IngameSystem = 1, KeyGuide = 2, CharaMaking = 3, TalkCharaName = 4, MapName = 5,
    MapEvent = 6, IngameMenu = 7, ItemName = 8, SimpleExplanation = 9, DetailedExplanation = 10,
    Bonfire = 11, NpcMenu = 12, PluralSelect = 13, BloodMessageSentence = 14, BloodMessageWordCategory = 15,
    BloodMessageWord = 16, BloodMessageConjunction = 17, BonfireName = 18, Shop = 19, WeaponType = 20,
    IconHelp = 21, DCOnlyMessage = 22, Win32OnlyMessage = 23, TitleMenu = 24, TitleFlow = 25, Prologue = 26,
}

readonly record struct MsgRef(int Category, int Id);

unsafe static class Game
{
    public static nint Base => Loader.GameBase;
    public static nint At(uint rva) => Base + (nint)rva;

    public static bool PrologueMatches(uint rva, byte[] expected) => Native.BytesMatch(At(rva), expected);

    /// True if the function starts with a jump another mod placed there.
    public static bool IsDetoured(uint rva) => Native.IsDetoured(At(rva));

    // ---- original (un-hooked) GetMessage, set by TextHook
    public static delegate* unmanaged<int, int, char*> GetMessageOriginal;

    public static string? GetMessage(MsgRef m)
    {
        if (GetMessageOriginal == null || m.Category == 0 && m.Id == 0) return null;
        char* s = GetMessageOriginal(m.Category, m.Id);
        return s == null ? null : new string(s);
    }

    // ---- static tables (filled by the game's CRT static initialisers; read lazily)

    public readonly record struct KeyEntry(int Index, int Code, MsgRef Us, MsgRef De, MsgRef Fr);
    public readonly record struct ActionEntry(int Index, MsgRef Name, int GameInput, int MenuInput);

    public static KeyEntry[] ReadKeyTable()
    {
        var res = new KeyEntry[Rva.KeyTableCount];
        byte* t = (byte*)At(Rva.KeyTable);
        for (int i = 0; i < res.Length; i++)
        {
            int* e = (int*)(t + i * Rva.KeyTableStride);
            res[i] = new KeyEntry(i, e[6], new MsgRef(e[0], e[1]), new MsgRef(e[2], e[3]), new MsgRef(e[4], e[5]));
        }
        return res;
    }

    public static ActionEntry[] ReadActionTable()
    {
        var res = new ActionEntry[Rva.ActionTableCount];
        byte* t = (byte*)At(Rva.ActionTable);
        for (int i = 0; i < res.Length; i++)
        {
            int* e = (int*)(t + i * Rva.ActionTableStride);
            res[i] = new ActionEntry(i, new MsgRef(e[0], e[1]), e[2], e[3]);
        }
        return res;
    }

    /// Same logic as the game (RVA 0xAF3EB0): 0 = US names, 1 = German layout, 2 = French layout.
    public static int KeyboardLayoutVariant()
    {
        int lang = (int)(GetKeyboardLayout(0) & 0xFF);
        return lang == 0x07 ? 1 : lang == 0x0C ? 2 : 0;
    }

    [DllImport("user32.dll")] static extern nint GetKeyboardLayout(uint thread);
}
