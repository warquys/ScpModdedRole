using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppPlayerRoles;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// What Il2CppInterop leaves out when a class derives from one of the game's.
/// </summary>
internal static unsafe class NativeFields
{
    private const int StaticFlag = 0x10;
    private const int MaxValueSize = 1024;

    /// <summary>
    /// An injected class starts with zeroed fields: the constructor of its parent in the game is not called.
    /// </summary>
    public static void RunGameConstructor(Il2CppObjectBase instance)
    {
        Type gameClass = instance.GetType();
        while (!gameClass.Assembly.GetName().Name.StartsWith("Assembly-CSharp"))
            gameClass = gameClass.BaseType;

        IntPtr nativeClass = Il2CppClassPointerStore.GetNativeClassPointer(gameClass);
        IntPtr constructor = IL2CPP.il2cpp_class_get_method_from_name(nativeClass, ".ctor", 0);
        IntPtr exception = IntPtr.Zero;
        IL2CPP.il2cpp_runtime_invoke(constructor, instance.Pointer, (void**)null, ref exception);
        Il2CppException.RaiseExceptionIfNecessary(exception);
    }

    /// <summary>
    /// Copies the fields two roles have in common, from PlayerRoleBase down.
    /// </summary>
    public static void Copy(PlayerRoleBase source, PlayerRoleBase destination)
    {
        IntPtr destinationClass = IL2CPP.il2cpp_object_get_class(destination.Pointer);
        IntPtr lastClass = Il2CppClassPointerStore<PlayerRoleBase>.NativeClassPtr;
        byte* buffer = stackalloc byte[MaxValueSize];
        IntPtr currentClass = IL2CPP.il2cpp_object_get_class(source.Pointer);
        while (currentClass != IntPtr.Zero)
        {
            if (IL2CPP.il2cpp_class_is_assignable_from(currentClass, destinationClass))
            {
                foreach (IntPtr field in GetInstanceFields(currentClass))
                    CopyField(source, destination, field, buffer);
            }
            if (currentClass == lastClass) return;
            currentClass = IL2CPP.il2cpp_class_get_parent(currentClass);
        }
    }

    /// <summary>
    /// Points the prefab's other components to the new role component, and returns how many fields changed.
    /// </summary>
    public static int ReplaceReferences(GameObject prefab, PlayerRoleBase oldRole, PlayerRoleBase newRole)
    {
        int count = 0;
        foreach (MonoBehaviour component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (component == null) continue;
            if (component.Pointer == oldRole.Pointer || component.Pointer == newRole.Pointer) continue;

            count += ReplaceReferences(component, oldRole, newRole);
        }
        return count;
    }

    private static int ReplaceReferences(MonoBehaviour component, PlayerRoleBase oldRole, PlayerRoleBase newRole)
    {
        int count = 0;
        IntPtr newRoleClass = IL2CPP.il2cpp_object_get_class(newRole.Pointer);
        IntPtr currentClass = IL2CPP.il2cpp_object_get_class(component.Pointer);
        while (currentClass != IntPtr.Zero && currentClass != Il2CppClassPointerStore<MonoBehaviour>.NativeClassPtr)
        {
            foreach (IntPtr field in GetInstanceFields(currentClass))
            {
                IntPtr fieldClass = GetFieldClass(field);
                if (IL2CPP.il2cpp_class_is_valuetype(fieldClass)) continue;
                if (!IL2CPP.il2cpp_class_is_assignable_from(fieldClass, newRoleClass)) continue;

                IntPtr value = IntPtr.Zero;
                IL2CPP.il2cpp_field_get_value(component.Pointer, field, &value);
                if (value != oldRole.Pointer) continue;

                IL2CPP.il2cpp_field_set_value(component.Pointer, field, (void*)newRole.Pointer);
                count++;
            }
            currentClass = IL2CPP.il2cpp_class_get_parent(currentClass);
        }
        return count;
    }

    private static void CopyField(PlayerRoleBase source, PlayerRoleBase destination, IntPtr field, byte* buffer)
    {
        IntPtr fieldClass = GetFieldClass(field);
        bool isValueType = IL2CPP.il2cpp_class_is_valuetype(fieldClass);
        uint alignment = 0;
        if (isValueType && IL2CPP.il2cpp_class_value_size(fieldClass, ref alignment) > MaxValueSize) return;

        IL2CPP.il2cpp_field_get_value(source.Pointer, field, buffer);
        // The game wants the address of a value, but a reference itself.
        void* value = isValueType ? buffer : *(void**)buffer;
        IL2CPP.il2cpp_field_set_value(destination.Pointer, field, value);
    }

    private static IntPtr GetFieldClass(IntPtr field)
        => IL2CPP.il2cpp_class_from_type(IL2CPP.il2cpp_field_get_type(field));

    private static List<IntPtr> GetInstanceFields(IntPtr nativeClass)
    {
        var fields = new List<IntPtr>();
        IntPtr iterator = IntPtr.Zero;
        IntPtr field = IL2CPP.il2cpp_class_get_fields(nativeClass, ref iterator);
        while (field != IntPtr.Zero)
        {
            if ((IL2CPP.il2cpp_field_get_flags(field) & StaticFlag) == 0) fields.Add(field);
            field = IL2CPP.il2cpp_class_get_fields(nativeClass, ref iterator);
        }
        return fields;
    }
}
