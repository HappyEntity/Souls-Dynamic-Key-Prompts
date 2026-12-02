namespace DynamicKeyPrompts;

/// A byte pattern ("48 8B 05 ? ? ? ?") searched for in the game's code, for builds whose
/// addresses are not known in advance.
sealed unsafe class Signature
{
    readonly short[] _bytes; // -1 = any byte
    readonly byte[] _head;   // the literal bytes the pattern starts with

    public string Name { get; }

    public Signature(string name, string pattern)
    {
        Name = name;
        _bytes = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t is "?" or "??" ? (short)-1 : Convert.ToInt16(t, 16)).ToArray();
        int n = 0;
        while (n < _bytes.Length && _bytes[n] >= 0) n++;
        if (n == 0) throw new ArgumentException($"signature {name} must start with a literal byte");
        _head = _bytes[..n].Select(b => (byte)b).ToArray();
    }

    /// Address of the only match in the module's first .text section; 0 if there is no match or more than one.
    public nint FindUnique(nint module)
    {
        var (start, size) = TextSection(module);
        var text = new ReadOnlySpan<byte>((void*)start, size);
        nint found = 0;
        int count = 0;
        for (int pos = 0; ;)
        {
            int i = text[pos..].IndexOf(_head);
            if (i < 0) break;
            pos += i;
            if (pos + _bytes.Length > text.Length) break;
            if (Matches(text[pos..])) { found = start + pos; count++; }
            pos++;
        }
        if (count != 1) Loader.Log($"signature {Name}: {count} matches");
        return count == 1 ? found : 0;
    }

    bool Matches(ReadOnlySpan<byte> at)
    {
        for (int k = _head.Length; k < _bytes.Length; k++)
            if (_bytes[k] >= 0 && at[k] != _bytes[k]) return false;
        return true;
    }

    /// Target of a RIP-relative operand: the disp32 sits at instruction+dispOffset, the instruction is length bytes long.
    public static nint RipTarget(nint instruction, int dispOffset, int length) =>
        instruction + length + *(int*)(instruction + dispOffset);

    static (nint start, int size) TextSection(nint module)
    {
        byte* b = (byte*)module;
        byte* nt = b + *(int*)(b + 0x3C);
        int sections = *(ushort*)(nt + 6);
        byte* sh = nt + 0x18 + *(ushort*)(nt + 0x14);
        for (int i = 0; i < sections; i++, sh += 40)
            if (new ReadOnlySpan<byte>(sh, 8).StartsWith(".text"u8))
                return (module + *(int*)(sh + 12), *(int*)(sh + 8));
        throw new InvalidOperationException("no .text section");
    }
}
