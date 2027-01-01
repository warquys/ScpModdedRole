using System.Collections.Immutable;
using System.Reflection.PortableExecutable;
using System.Text;
using Iced.Intel;
using Mono.Cecil;

namespace ScpModdedRole.RoleIdAudit;

/// <summary>
/// The client's compiled methods: their addresses come from the files MelonLoader generates (Il2CppAssemblies), their code
/// from GameAssembly.dll, which is only read.
/// </summary>
internal sealed class NativeMethods
{
    #region Properties & Variables

    private const int MapMagic = 1297370453;
    private const int MapVersion = 1;
    private const int MaxMethodBytes = 0x10000;

    private readonly PEReader _gameAssembly;
    private readonly long[] _starts;
    private readonly Dictionary<string, List<long>> _addressesByKey = [];
    private readonly Dictionary<long, List<string>> _keysByAddress = [];
    private readonly Dictionary<long, NativeCode> _codeByAddress = [];

    #endregion

    #region Constructor & Destructor

    public NativeMethods(string clientDirectory)
    {
        _gameAssembly = new PEReader(
            File.OpenRead(Path.Combine(clientDirectory, "GameAssembly.dll")),
            PEStreamOptions.PrefetchEntireImage);

        string interopDirectory = Path.Combine(clientDirectory, "MelonLoader", "Il2CppAssemblies");
        string mapPath = Path.Combine(interopDirectory, "MethodAddressToToken.db");
        using var map = new BinaryReader(File.OpenRead(mapPath), Encoding.UTF8);
        if (map.ReadInt32() != MapMagic || map.ReadInt32() != MapVersion)
            throw new InvalidDataException("Unknown MethodAddressToToken.db format");

        int assemblyCount = map.ReadInt32();
        int methodCount = map.ReadInt32();
        int dataPosition = map.ReadInt32();
        var modules = new ModuleDefinition[assemblyCount];
        for (int i = 0; i < assemblyCount; i++)
        {
            string path = Path.Combine(interopDirectory, map.ReadString().Split(',')[0] + ".dll");
            modules[i] = File.Exists(path) ? ModuleDefinition.ReadModule(path) : null;
        }

        map.BaseStream.Position = dataPosition;
        long[] addresses = new long[methodCount];
        for (int i = 0; i < methodCount; i++)
            addresses[i] = map.ReadInt64();
        for (int i = 0; i < methodCount; i++)
        {
            int token = map.ReadInt32();
            ModuleDefinition module = modules[map.ReadInt32()];
            if (module != null && module.LookupToken(token) is MethodDefinition method) Add(method, addresses[i]);
        }
        _starts = addresses.Distinct().Order().ToArray();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Same key for a method of the server's Assembly-CSharp and for its client twin.
    /// </summary>
    public static string GetKey(MethodReference method, bool isClient = false)
    {
        string type = method.DeclaringType.FullName;
        if (isClient && type.StartsWith("Il2Cpp")) type = type["Il2Cpp".Length..].TrimStart('.');
        return $"{Clean(type)}::{Clean(method.Name)}/{method.Parameters.Count}";
    }

    public IReadOnlyList<long> Find(string key) => _addressesByKey.TryGetValue(key, out List<long> addresses) ? addresses : [];

    /// <summary>
    /// Other methods the linker folded onto the same code: a hook on one is a hook on all.
    /// </summary>
    public IReadOnlyList<string> FindSharing(long address)
        => _keysByAddress.TryGetValue(address, out List<string> keys) ? keys : [];

    public NativeCode Read(long start)
    {
        if (_codeByAddress.TryGetValue(start, out NativeCode knownCode)) return knownCode;

        NativeCode code = Decode(start, ReadBytes(start));
        _codeByAddress[start] = code;
        return code;
    }

    private void Add(MethodDefinition method, long address)
    {
        string key = GetKey(method, isClient: true);
        if (!_addressesByKey.TryGetValue(key, out List<long> addresses))
        {
            addresses = [];
            _addressesByKey[key] = addresses;
        }
        addresses.Add(address);

        if (!_keysByAddress.TryGetValue(address, out List<string> keys))
        {
            keys = [];
            _keysByAddress[address] = keys;
        }
        keys.Add(key);
    }

    // The interop replaces what C# does not allow in a name.
    private static string Clean(string name)
        => string.Concat(name.Select(character => IsKept(character) ? character : '_'))
            .Replace("..ctor", "._ctor")
            .TrimStart('.');

    private static bool IsKept(char character) => char.IsLetterOrDigit(character) || character is '.' or '/';

    private byte[] ReadBytes(long start)
    {
        int nextIndex = Array.BinarySearch(_starts, start) + 1;
        long size = MaxMethodBytes;
        if (nextIndex < _starts.Length) size = Math.Min(size, _starts[nextIndex] - start);

        PEMemoryBlock block = _gameAssembly.GetSectionData((int)start);
        ImmutableArray<byte> content = block.GetContent(0, (int)Math.Min(size, block.Length));
        return content.ToArray();
    }

    private static NativeCode Decode(long start, byte[] bytes)
    {
        var code = new NativeCode();
        long end = start + bytes.Length;
        long farthestJump = 0;
        var decoder = Iced.Intel.Decoder.Create(64, new ByteArrayCodeReader(bytes), (ulong)start);
        while (decoder.IP < (ulong)end)
        {
            Instruction instruction = decoder.Decode();
            bool isPadding = instruction.Mnemonic == Mnemonic.Int3 && (long)instruction.IP > farthestJump;
            if (instruction.IsInvalid || isPadding) break;

            code.InstructionCount++;
            if (Touches8Bits(instruction)) code.ByteInstructionCount++;
            if (!IsBranch(instruction)) continue;

            long target = (long)instruction.NearBranchTarget;
            if (target > start && target < end) farthestJump = Math.Max(farthestJump, target);
            else code.Calls.Add(target);
        }
        return code;
    }

    private static bool IsBranch(in Instruction instruction)
        => instruction.IsCallNear || instruction.IsJmpNear || instruction.IsJmpShort || instruction.IsJccShortOrNear;

    private static bool Touches8Bits(in Instruction instruction)
    {
        if (instruction.MemorySize is MemorySize.Int8 or MemorySize.UInt8) return true;

        for (int i = 0; i < instruction.OpCount; i++)
        {
            if (instruction.GetOpKind(i) == OpKind.Register && instruction.GetOpRegister(i).IsGPR8()) return true;
        }
        return false;
    }

    #endregion

    #region Nested

    internal sealed class NativeCode
    {
        public HashSet<long> Calls { get; } = [];
        public int InstructionCount { get; set; }
        public int ByteInstructionCount { get; set; }
    }

    #endregion
}
