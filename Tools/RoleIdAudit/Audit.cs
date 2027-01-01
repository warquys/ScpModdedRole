using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ScpModdedRole.RoleIdAudit;

internal enum Kind
{
    LookupById,
    Network,
    Stored,
    RoleList,
}

/// <summary>
/// One place of the game's code that depends on a RoleTypeId.
/// </summary>
internal sealed class Site
{
    public required Kind Kind { get; init; }
    public required MethodDefinition Method { get; init; }
    public required string Usage { get; init; }

    /// <summary>
    /// The method called there, or <see langword="null"/> when a field is written.
    /// </summary>
    public MethodReference Callee { get; init; }
}

/// <summary>
/// Finds, in the server's Assembly-CSharp (same source as the client's), everything that depends on a RoleTypeId.
/// </summary>
internal sealed class Audit
{
    #region Properties & Variables

    private const string RoleIdName = "PlayerRoles.RoleTypeId";
    private const int NeighbourDistance = 2;

    // What RoleTypeId would take as an int.
    private const int WidenedSize = 4;

    private readonly ModuleDefinition _module;

    public List<Site> Sites { get; } = [];
    public List<FieldDefinition> Fields { get; } = [];
    public HashSet<string> Generics { get; } = [];
    public HashSet<MethodDefinition> Methods { get; } = [];

    #endregion

    #region Constructor & Destructor

    public Audit(string managedDirectory)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(managedDirectory);
        _module = ModuleDefinition.ReadModule(
            Path.Combine(managedDirectory, "Assembly-CSharp.dll"),
            new ReaderParameters { AssemblyResolver = resolver });
        foreach (TypeDefinition type in _module.GetTypes())
        {
            if (type.FullName != RoleIdName) Scan(type);
        }
    }

    #endregion

    #region Methods

    public static bool IsRoleId(TypeReference type) => type.FullName == RoleIdName;

    public static bool Mentions(TypeReference type) => type switch
    {
        GenericInstanceType generic => generic.GenericArguments.Any(Mentions),
        TypeSpecification specification => Mentions(specification.ElementType),
        _ => IsRoleId(type),
    };

    /// <summary>
    /// Could this RoleTypeId field grow from 1 to 4 bytes without moving the fields after it?
    /// </summary>
    public static bool FitsInPadding(FieldDefinition field)
    {
        var siblings = field.DeclaringType.Fields
            .Where(sibling => sibling.IsStatic == field.IsStatic && !sibling.HasConstant)
            .ToList();
        int offset = 0;
        for (int i = 0; i < siblings.Count; i++)
        {
            (int size, int alignment) = GetLayout(siblings[i].FieldType);
            offset = Align(offset, alignment);
            if (siblings[i] == field)
            {
                if (offset % WidenedSize != 0) return false;
                if (i == siblings.Count - 1) return true;

                int nextAlignment = GetLayout(siblings[i + 1].FieldType).Alignment;
                return Align(offset + size, nextAlignment) >= offset + WidenedSize;
            }
            offset += size;
        }
        return false;
    }

    /// <summary>
    /// Is it written by Unity in the game's asset files, one byte per value?
    /// </summary>
    public static bool IsSerialized(FieldDefinition field)
    {
        if (field.IsStatic || field.IsInitOnly || field.IsNotSerialized) return false;

        bool isMarked = field.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "SerializeField");
        if (!field.IsPublic && !isMarked) return false;
        return field.DeclaringType.IsSerializable || DerivesFromUnityObject(field.DeclaringType);
    }

    private void Scan(TypeDefinition type)
    {
        Fields.AddRange(type.Fields.Where(field => !field.HasConstant && Mentions(field.FieldType)));
        foreach (FieldDefinition field in type.Fields)
            NoteGeneric(field.FieldType);
        foreach (MethodDefinition method in type.Methods)
            Scan(method);
    }

    private void NoteGeneric(TypeReference type)
    {
        bool isClosedGeneric = type is GenericInstanceType && Mentions(type) && !type.ContainsGenericParameter;
        bool isRoleArray = type is ArrayType array && IsRoleId(array.ElementType);
        if (isClosedGeneric || isRoleArray) Generics.Add(type.FullName);
    }

    private void Scan(MethodDefinition method)
    {
        if (!method.HasBody) return;

        bool usesRoleId = Mentions(method.ReturnType)
            || method.Parameters.Any(parameter => Mentions(parameter.ParameterType))
            || method.Body.Variables.Any(variable => Mentions(variable.VariableType));
        foreach (Instruction instruction in method.Body.Instructions)
        {
            if (instruction.Operand is FieldReference field && Mentions(field.FieldType))
            {
                usesRoleId = true;
                if (instruction.OpCode.Code is Code.Stfld or Code.Stsfld)
                    Add(Kind.Stored, method, field.FullName.Split(' ')[^1], null);
            }
            else if (instruction.Operand is MethodReference callee)
            {
                usesRoleId |= ScanCall(method, callee, instruction);
            }
        }
        if (usesRoleId) Methods.Add(method);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the call involves a RoleTypeId.
    /// </summary>
    private bool ScanCall(MethodDefinition method, MethodReference callee, Instruction instruction)
    {
        string name = callee.Name;
        NoteGeneric(callee.DeclaringType);
        bool waitsForRoles = name == "add_OnLoaded" && callee.DeclaringType.Name == "PlayerRoleLoader";
        if (name == "get_AllRoles" || waitsForRoles)
        {
            Add(Kind.RoleList, method, name, callee);
            return true;
        }

        if (name is "WriteRoleType" or "ReadRoleType")
            Add(Kind.Network, method, name, callee);
        else if (name is "ReadSByte" or "WriteSByte" && GetNeighbours(instruction).Any(HandlesRoleId))
            Add(Kind.Network, method, $"{name} (role)", callee);
        else if (IsLookupById(callee, out MethodDefinition target))
            Add(Kind.LookupById, method, $"{target.DeclaringType.Name}.{name}", callee);

        return IsRoleId(callee.ReturnType)
            || TakesRoleId(callee)
            || Mentions(callee.DeclaringType)
            || callee is GenericInstanceMethod generic && generic.GenericArguments.Any(Mentions);
    }

    private bool IsLookupById(MethodReference callee, out MethodDefinition target)
    {
        target = TakesRoleId(callee) ? callee.Resolve() : null;
        return target != null
            && target.Module == _module
            && !target.IsConstructor
            && target.ReturnType.MetadataType != MetadataType.Void;
    }

    private static bool TakesRoleId(MethodReference method)
        => method.Parameters.Any(parameter => IsRoleId(parameter.ParameterType));

    private static bool HandlesRoleId(Instruction instruction) => instruction.Operand switch
    {
        MethodReference method => IsRoleId(method.ReturnType) || TakesRoleId(method),
        FieldReference field => IsRoleId(field.FieldType),
        _ => false,
    };

    private static IEnumerable<Instruction> GetNeighbours(Instruction instruction)
    {
        Instruction previous = instruction.Previous;
        Instruction next = instruction.Next;
        for (int i = 0; i < NeighbourDistance; i++)
        {
            if (previous != null)
            {
                yield return previous;
                previous = previous.Previous;
            }
            if (next != null)
            {
                yield return next;
                next = next.Next;
            }
        }
    }

    private void Add(Kind kind, MethodDefinition method, string usage, MethodReference callee)
        => Sites.Add(new Site { Kind = kind, Method = method, Usage = usage, Callee = callee });

    private static int Align(int offset, int alignment) => (offset + alignment - 1) / alignment * alignment;

    private static (int Size, int Alignment) GetLayout(TypeReference type)
    {
        switch (type.MetadataType)
        {
            case MetadataType.Boolean or MetadataType.Byte or MetadataType.SByte:
                return (1, 1);
            case MetadataType.Int16 or MetadataType.UInt16 or MetadataType.Char:
                return (2, 2);
            case MetadataType.Int32 or MetadataType.UInt32 or MetadataType.Single:
                return (4, 4);
            case MetadataType.ValueType:
                TypeDefinition definition = type.Resolve();
                return definition == null ? (8, 8) : GetStructLayout(definition);
            default:
                return (8, 8);
        }
    }

    private static (int Size, int Alignment) GetStructLayout(TypeDefinition type)
    {
        int size = 0;
        int alignment = 1;
        // An enum has a single instance field, of its underlying type.
        foreach (FieldDefinition field in type.Fields.Where(field => !field.IsStatic))
        {
            (int fieldSize, int fieldAlignment) = GetLayout(field.FieldType);
            size = Align(size, fieldAlignment) + fieldSize;
            alignment = Math.Max(alignment, fieldAlignment);
        }
        return (Math.Max(1, Align(size, alignment)), alignment);
    }

    private static bool DerivesFromUnityObject(TypeDefinition type)
    {
        for (TypeDefinition current = type; current != null; current = current.BaseType?.Resolve())
        {
            if (current.FullName == "UnityEngine.Object") return true;
        }
        return false;
    }

    #endregion
}
