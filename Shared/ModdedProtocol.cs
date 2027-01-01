using System;
using System.IO;
using Anomaly.Shared.Networking;

namespace ScpModdedRole.Protocol;

/// <summary>
/// Wire constants shared by the server and the client.
/// </summary>
public static class ModdedProtocol
{
    /// <summary>
    /// Raise only when the format of a message changes: a client on another version sees the fallback roles.
    /// </summary>
    public const uint Version = 2;

    /// <summary>
    /// The RoleTypeId every modded role has in the game's role message. It is followed by <c>RoleSheet.NetworkId</c>
    /// (int) and by the lent id (sbyte), then by the game's usual spawn data. It is never the id of a role in memory.
    /// </summary>
    public const sbyte Carrier = sbyte.MaxValue;

    internal static string Cut(string text, int max)
    {
        if (text == null) return "";
        return text.Length > max ? text.Substring(0, max) : text;
    }

    internal static void WriteIds(BinaryWriter writer, int[] networkIds)
    {
        writer.Write((ushort)networkIds.Length);
        foreach (int networkId in networkIds)
            writer.Write(networkId);
    }

    internal static int[] ReadIds(BinaryReader reader, int max)
    {
        int[] networkIds = new int[Math.Min((int)reader.ReadUInt16(), max)];
        for (int i = 0; i < networkIds.Length; i++)
            networkIds[i] = reader.ReadInt32();
        return networkIds;
    }
}

/// <summary>
/// What a client must know of a modded role before the first player has it.
/// </summary>
public sealed class RoleSheet
{
    public const int MaxId = 64;
    public const int MaxName = 128;
    public const int MaxPath = 256;
    public const int MaxVersion = 32;

    private const int FixedSize = 40;
    private const int BytesPerCharacter = 3;

    /// <summary>
    /// <c>ModdedRoleAttribute.RoleModdedId</c>.
    /// </summary>
    public string Id = "";

    /// <summary>
    /// Stands for <see cref="Id"/> in every other message. Chosen by the server, new at each registration: a confirmation
    /// of the previous registration is then worthless. Never 0.
    /// </summary>
    public int NetworkId;

    /// <summary>
    /// Vanilla role whose resources are used; -1 when <see cref="Resource"/> gives them.
    /// </summary>
    public sbyte Body;

    /// <summary>
    /// Name of the prefab given to <c>ModdedRoles.RegisterResource</c>, or empty.
    /// </summary>
    public string Resource = "";
    public byte Team;
    public byte Red;
    public byte Green;
    public byte Blue;
    public string Name = "";

    /// <summary>
    /// Version of the assembly holding the role's class. A client with another version does not use its own class.
    /// </summary>
    public string ClassVersion = "";

    /// <summary>
    /// No vanilla role to imitate: a client without the class sees the fallback role.
    /// </summary>
    public bool RequiresClientClass => Body < 0;

    /// <summary>
    /// Upper bound of the bytes <see cref="Write"/> produces.
    /// </summary>
    public int Size
    {
        get
        {
            int characters = Math.Min(Id.Length, MaxId)
                + Math.Min(Name.Length, MaxName)
                + Math.Min(Resource.Length, MaxPath)
                + Math.Min(ClassVersion.Length, MaxVersion);
            return FixedSize + BytesPerCharacter * characters;
        }
    }

    public void Write(BinaryWriter writer)
    {
        writer.Write(ModdedProtocol.Cut(Id, MaxId));
        writer.Write(NetworkId);
        writer.Write(Body);
        writer.Write(ModdedProtocol.Cut(Resource, MaxPath));
        writer.Write(Team);
        writer.Write(Red);
        writer.Write(Green);
        writer.Write(Blue);
        writer.Write(ModdedProtocol.Cut(Name, MaxName));
        writer.Write(ModdedProtocol.Cut(ClassVersion, MaxVersion));
    }

    public static RoleSheet Read(BinaryReader reader) => new()
    {
        Id = reader.ReadString(),
        NetworkId = reader.ReadInt32(),
        Body = reader.ReadSByte(),
        Resource = reader.ReadString(),
        Team = reader.ReadByte(),
        Red = reader.ReadByte(),
        Green = reader.ReadByte(),
        Blue = reader.ReadByte(),
        Name = reader.ReadString(),
        ClassVersion = reader.ReadString(),
    };
}

/// <summary>
/// Client -> server: "I run ScpModdedRole", once per connection.
/// </summary>
public sealed class ModdedHello : AuthenticatedClientToServerMessage, IAnomalyMessage
{
    public const string Name = "scpmoddedrole:hello";

    public string MessageName => Name;
    public MessageChannel TransportChannel => MessageChannel.ReliableOrdered;
    public override int MaxPayloadBytes => 4;
    public uint ProtocolVersion { get; set; } = ModdedProtocol.Version;
    public void Serialize(BinaryWriter writer) => writer.Write(ProtocolVersion);
    public void Deserialize(BinaryReader reader) => ProtocolVersion = reader.ReadUInt32();
}

/// <summary>
/// Server -> client: roles added (or changed) and removed. <see cref="Reset"/>: forget everything first.
/// </summary>
public sealed class ModdedSheets : AuthenticatedServerToClientMessage, IAnomalyMessage
{
    public const string Name = "scpmoddedrole:sheets";
    public const int MaxBytes = 60 * 1024;
    public const int MaxSheets = 255;
    public const int MaxRemoved = 1024;

    public string MessageName => Name;
    public MessageChannel TransportChannel => MessageChannel.ReliableOrdered;
    public override int MaxPayloadBytes => MaxBytes;
    public bool Reset { get; set; }
    public RoleSheet[] Sheets { get; set; } = [];
    public int[] Removed { get; set; } = [];

    public void Serialize(BinaryWriter writer)
    {
        writer.Write(Reset);
        writer.Write((byte)Sheets.Length);
        foreach (RoleSheet sheet in Sheets)
            sheet.Write(writer);
        ModdedProtocol.WriteIds(writer, Removed);
    }

    public void Deserialize(BinaryReader reader)
    {
        Reset = reader.ReadBoolean();
        Sheets = new RoleSheet[reader.ReadByte()];
        for (int i = 0; i < Sheets.Length; i++)
            Sheets[i] = RoleSheet.Read(reader);
        Removed = ModdedProtocol.ReadIds(reader, MaxRemoved);
    }
}

/// <summary>
/// Client -> server: roles built and usable, by network id. The server only sends the carrier for those; other modded
/// roles look like their fallback role to this client.
/// </summary>
public sealed class ModdedReady : AuthenticatedClientToServerMessage, IAnomalyMessage
{
    public const string Name = "scpmoddedrole:ready";
    public const int Max = 512;

    public string MessageName => Name;
    public MessageChannel TransportChannel => MessageChannel.ReliableOrdered;
    public override int MaxPayloadBytes => 2 + Max * 4;
    public int[] Ids { get; set; } = [];

    public void Serialize(BinaryWriter writer) => ModdedProtocol.WriteIds(writer, Ids);

    public void Deserialize(BinaryReader reader) => Ids = ModdedProtocol.ReadIds(reader, Max);
}

/// <summary>
/// Server -> client: which role each lent RoleTypeId stands for (0 = none any more). The role message repeats it, so
/// this one only matters for what else carries an id: corpses, damage, abilities.
/// </summary>
public sealed class ModdedLent : AuthenticatedServerToClientMessage, IAnomalyMessage
{
    public const string Name = "scpmoddedrole:lent";

    public string MessageName => Name;
    public MessageChannel TransportChannel => MessageChannel.ReliableOrdered;
    public override int MaxPayloadBytes => 1 + 256 * 5;
    public sbyte[] Lent { get; set; } = [];
    public int[] Ids { get; set; } = [];

    public void Serialize(BinaryWriter writer)
    {
        writer.Write((byte)Lent.Length);
        for (int i = 0; i < Lent.Length; i++)
        {
            writer.Write(Lent[i]);
            writer.Write(Ids[i]);
        }
    }

    public void Deserialize(BinaryReader reader)
    {
        int count = reader.ReadByte();
        Lent = new sbyte[count];
        Ids = new int[count];
        for (int i = 0; i < count; i++)
        {
            Lent[i] = reader.ReadSByte();
            Ids[i] = reader.ReadInt32();
        }
    }
}

/// <summary>
/// All ModdedRoles messages, registered the same way on both sides.
/// </summary>
public static class ModdedMessages
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;

        _registered = true;
        AnomalyMessageRegistry.Register(ModdedHello.Name, () => new ModdedHello());
        AnomalyMessageRegistry.Register(ModdedSheets.Name, () => new ModdedSheets());
        AnomalyMessageRegistry.Register(ModdedReady.Name, () => new ModdedReady());
        AnomalyMessageRegistry.Register(ModdedLent.Name, () => new ModdedLent());
    }
}
