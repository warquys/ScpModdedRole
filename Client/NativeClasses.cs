using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.Runtime;
using Il2CppInterop.Runtime.Runtime.VersionSpecific.Class;
using MelonLoader;

namespace ScpModdedRole;

/// <summary>
/// The game's interfaces a role class implements: the interop exposes them as classes, that C# cannot implement.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GameInterfacesAttribute : Attribute
{
    public GameInterfacesAttribute(params Type[] interfaces)
    {
        Interfaces = interfaces;
    }

    public Type[] Interfaces { get; }
}

/// <summary>
/// Adds role classes to the game's own type system.
/// </summary>
/// <remarks>
/// Il2CppInterop refuses a parent class with empty slots in its virtual table, or whose methods use a type it cannot name,
/// and the game's roles have both. So it is only shown the methods the new class overrides; the other slots are put back
/// afterwards.
/// </remarks>
internal static unsafe class NativeClasses
{
    #region Properties & Variables

    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags AnyDeclared
        = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly Queue<Type> WaitingTypes = new();

    public static bool IsWaiting => WaitingTypes.Count > 0;

    #endregion

    #region Methods

    /// <summary>
    /// The virtual table of a class is filled when the game first uses the class. A role added while the mods load may
    /// have to wait for the main menu, always before a connection.
    /// </summary>
    public static void Add(Type type)
    {
        if (!TryAdd(type)) WaitingTypes.Enqueue(type);
    }

    /// <summary>
    /// To call now and then until nothing waits.
    /// </summary>
    public static void Retry()
    {
        for (int count = WaitingTypes.Count; count > 0; count--)
            Add(WaitingTypes.Dequeue());
    }

    public static bool IsKnown(Type type) => Il2CppClassPointerStore.GetNativeClassPointer(type) != IntPtr.Zero;

    private static bool TryAdd(Type type)
    {
        if (IsKnown(type)) return true;

        // Classes of the game are known as soon as their wrapper is initialized; a modder's own base class is not.
        Type parent = type.BaseType;
        RuntimeHelpers.RunClassConstructor(parent.TypeHandle);
        if (!TryAdd(parent)) return false;

        IntPtr parentPointer = Il2CppClassPointerStore.GetNativeClassPointer(parent);
        FillVirtualTable(parentPointer);
        INativeClassStruct parentClass = UnityVersionHandler.Wrap((Il2CppClass*)parentPointer);
        List<int> hiddenSlots = FindHiddenSlots(type, parentClass, out VirtualInvokeData filler);
        if (filler.method == null) return false;

        List<VirtualInvokeData> hiddenMethods = Register(type, parentClass.VTable, hiddenSlots, filler);
        INativeClassStruct addedClass = Wrap(type);
        // Left out by the injector: without it the garbage collector does not look inside the role.
        addedClass.HasReferences = true;
        Restore(addedClass.VTable, hiddenSlots, hiddenMethods);

        if (Mod.Verbose) MelonLogger.Msg($"ScpModdedRole: class {type.FullName} added to the game.");
        return true;
    }

    /// <summary>
    /// Lists the methods the new class does not declare, and picks one the injector accepts to stand for all of them.
    /// </summary>
    private static List<int> FindHiddenSlots(Type type, INativeClassStruct parentClass, out VirtualInvokeData filler)
    {
        filler = default;
        var hiddenSlots = new List<int>();
        VirtualInvokeData* table = parentClass.VTable;
        for (int slot = 0; slot < parentClass.VTableCount; slot++)
        {
            VirtualInvokeData entry = table[slot];
            string name = GetMethodName(entry);
            // The injector puts its own there.
            if (name == "Finalize") continue;
            if (name != null && type.GetMember(name, AnyDeclared).Length > 0) continue;

            hiddenSlots.Add(slot);
            if (filler.method == null && IsUsableAsFiller(entry, name)) filler = entry;
        }
        return hiddenSlots;
    }

    private static string GetMethodName(VirtualInvokeData entry)
        => entry.method == null ? null : Marshal.PtrToStringUTF8(UnityVersionHandler.Wrap(entry.method).Name);

    private static bool IsUsableAsFiller(VirtualInvokeData entry, string name)
        => !string.IsNullOrEmpty(name)
            && entry.methodPtr != IntPtr.Zero
            && UnityVersionHandler.Wrap(entry.method).ParametersCount == 0;

    /// <summary>
    /// Returns the methods that were hidden, already put back in the parent class.
    /// </summary>
    private static List<VirtualInvokeData> Register(
        Type type,
        VirtualInvokeData* parentTable,
        List<int> hiddenSlots,
        VirtualInvokeData filler)
    {
        var hiddenMethods = new List<VirtualInvokeData>();
        foreach (int slot in hiddenSlots)
        {
            hiddenMethods.Add(parentTable[slot]);
            parentTable[slot] = filler;
        }

        GameInterfacesAttribute gameInterfaces = type.GetCustomAttribute<GameInterfacesAttribute>();
        var options = new RegisterTypeOptions
        {
            LogSuccess = Mod.Verbose,
            Interfaces = gameInterfaces == null ? Type.EmptyTypes : gameInterfaces.Interfaces,
        };
        AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
        try
        {
            ClassInjector.RegisterTypeInIl2Cpp(type, options);
        }
        finally
        {
            AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve;
            Restore(parentTable, hiddenSlots, hiddenMethods);
        }
        return hiddenMethods;
    }

    private static void Restore(VirtualInvokeData* table, List<int> slots, List<VirtualInvokeData> methods)
    {
        for (int i = 0; i < slots.Count; i++)
            table[slots[i]] = methods[i];
    }

    private static INativeClassStruct Wrap(Type type)
        => UnityVersionHandler.Wrap((Il2CppClass*)Il2CppClassPointerStore.GetNativeClassPointer(type));

    /// <summary>
    /// Makes the game fill the virtual table of a class, which it does when a virtual method is first looked up.
    /// </summary>
    private static void FillVirtualTable(IntPtr nativeClass)
    {
        Type helpers = typeof(ClassInjector).Assembly.GetType("Il2CppInterop.Runtime.Injection.InjectorHelpers", true);
        helpers.GetMethod("Setup", AnyStatic).Invoke(null, null);
        var classInit = (Delegate)helpers.GetField("ClassInit", AnyStatic).GetValue(null);
        IntPtr classInitPointer = Marshal.GetFunctionPointerForDelegate(classInit);
        ((delegate* unmanaged[Cdecl]<IntPtr, void>)classInitPointer)(nativeClass);

        IntPtr unusedRole = IL2CPP.il2cpp_object_new(nativeClass);
        IntPtr method = IL2CPP.il2cpp_class_get_method_from_name(nativeClass, "get_Team", 0);
        if (unusedRole == IntPtr.Zero || method == IntPtr.Zero) return;

        INativeClassStruct wrapped = UnityVersionHandler.Wrap((Il2CppClass*)nativeClass);
        if (wrapped.IsVtableInitialized) IL2CPP.il2cpp_object_get_virtual_method(unusedRole, method);
    }

    #endregion

    #region Handlers

    // The injector asks for "Mirror" where the interop's assembly is "Il2CppMirror".
    private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs request)
    {
        string interopName = "Il2Cpp" + new AssemblyName(request.Name).Name;
        return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == interopName);
    }

    #endregion
}
