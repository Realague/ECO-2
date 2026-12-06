using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Voxel.Core;

namespace Voxel.Client
{
    // Players' commands (Command): typed in the console (CommandConsole) or sent by the map's
    // "teleport here", run by the server, which answers the player who sent them. Every player may
    // use them. A teleport is applied by the player's own machine, since each player moves its own
    // body (owner-authoritative NetworkTransform): the server only tells it where to go.
    //
    // A spawn takes place where the player aims: the client sends the column under its crosshair
    // with the command.
    public class CommandSync : MonoBehaviour
    {
        private const string RunMessage = "Cmd.Run";
        private const string ReplyMessage = "Cmd.Reply";
        private const string TeleportMessage = "Cmd.Teleport";

        // /fly: the player's machine allows flight or not (1 on, 0 off, -1 switched), and says so.
        private const string FlyMessage = "Cmd.Fly";

        // How far ahead of the player a spawn takes place when the crosshair is on nothing.
        private const float SpawnDistance = 3f;

        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private WorldSync worldSync;
        [SerializeField] private EcosystemSync ecosystemSync;
        [SerializeField] private ClaimSync claimSync;
        [SerializeField] private InventorySync inventorySync;
        [SerializeField] private SkillSync skillSync;

        private bool serverRunning;
        private bool clientRunning;

        // The server's answers to this machine's commands, for the console.
        public event Action<string> Replied;

        private CustomMessagingManager Messaging => networkManager.CustomMessagingManager;

        // To call right after the server or host has started.
        public void StartServer()
        {
            serverRunning = true;
            Messaging.RegisterNamedMessageHandler(RunMessage, OnRun);
        }

        // To call right after a client's connection has been launched.
        public void StartClient()
        {
            clientRunning = true;
            Messaging.RegisterNamedMessageHandler(ReplyMessage, OnReply);
            Messaging.RegisterNamedMessageHandler(TeleportMessage, OnTeleport);
            Messaging.RegisterNamedMessageHandler(FlyMessage, OnFly);
        }

        public void Stop()
        {
            serverRunning = false;
            clientRunning = false;
        }

        // Sends a command typed by the local player.
        public void Run(string text)
        {
            if (!serverRunning && !clientRunning) return;
            if (text.Length > Command.MaxLength) text = text.Substring(0, Command.MaxLength);

            AimedColumn(out int aimX, out int aimZ);
            if (serverRunning)
            {
                Execute(networkManager.LocalClientId, text, aimX, aimZ);
                return;
            }

            using (var writer = new FastBufferWriter(64, Allocator.Temp, 1024))
            {
                writer.WriteValueSafe(text);
                writer.WriteValueSafe(aimX);
                writer.WriteValueSafe(aimZ);
                Messaging.SendNamedMessage(RunMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        // The block column under the crosshair, within reach, or a few blocks ahead of the player.
        private void AimedColumn(out int x, out int z)
        {
            x = z = -1;
            World world = worldSync.World;
            Camera eye = Camera.main;
            if (world == null || eye == null) return;

            Vector3 origin = eye.transform.position;
            Vector3 forward = eye.transform.forward;
            if (VoxelRaycast.Cast(world, origin.ToNumerics(), forward.ToNumerics(), PlayerRules.Reach, out VoxelHit hit))
            {
                x = hit.Block.X;
                z = hit.Block.Z;
                return;
            }

            Vector3 ahead = origin + new Vector3(forward.x, 0f, forward.z).normalized * SpawnDistance;
            x = Mathf.FloorToInt(ahead.x);
            z = Mathf.FloorToInt(ahead.z);
        }

        private void OnRun(ulong senderId, FastBufferReader reader)
        {
            if (!serverRunning) return;

            reader.ReadValueSafe(out string text);
            reader.ReadValueSafe(out int aimX);
            reader.ReadValueSafe(out int aimZ);
            if (text.Length > Command.MaxLength) return;

            Execute(senderId, text, aimX, aimZ);
        }

        // Server side: runs a player's command and answers them.
        private void Execute(ulong clientId, string text, int aimX, int aimZ)
        {
            if (!Command.TryParse(text, out Command command, out string error))
            {
                Reply(clientId, error);
                return;
            }

            switch (command.Kind)
            {
                case CommandKind.Fly:
                    SendFly(clientId, command.On.HasValue ? (command.On.Value ? 1 : 0) : -1);
                    break;
                case CommandKind.Help:
                    Reply(clientId, Command.HelpText);
                    break;
                case CommandKind.Players:
                    Reply(clientId, PlayerList(clientId));
                    break;
                case CommandKind.TeleportTo:
                    TeleportToPoint(clientId, command);
                    break;
                case CommandKind.TeleportToPlayer:
                    TeleportToPlayer(clientId, command.Player);
                    break;
                case CommandKind.Spawn:
                    Spawn(clientId, command, aimX, aimZ);
                    break;
                case CommandKind.Give:
                    Give(clientId, command);
                    break;
                case CommandKind.SkillList:
                case CommandKind.SkillXp:
                case CommandKind.SkillReset:
                    Skill(clientId, command);
                    break;
            }
        }

        // The /skill commands: a player's skills listed, experience given or taken, skills forgotten.
        private void Skill(ulong clientId, Command command)
        {
            ulong target = command.Player < 0 ? clientId : (ulong)command.Player;
            if (!networkManager.ConnectedClients.ContainsKey(target))
            {
                Reply(clientId, $"There is no player #{command.Player}. /players lists them.");
                return;
            }

            if (skillSync == null)
            {
                Reply(clientId, "Skills are not available on this server.");
                return;
            }

            string whose = target == clientId ? "your" : $"player #{target}'s";
            SkillDefinition skill = null;
            if (!string.IsNullOrEmpty(command.Name) && !skillSync.TryFindSkill(command.Name, out skill))
            {
                Reply(clientId, $"There is no skill called '{command.Name}'. Skills: {skillSync.SkillNames()}.");
                return;
            }

            switch (command.Kind)
            {
                case CommandKind.SkillList:
                    Reply(clientId, skillSync.Describe(target) ?? $"No skills known for player #{target}.");
                    break;

                case CommandKind.SkillXp:
                    if (!skillSync.AddXp(target, skill, command.Amount, out SkillProgress progress))
                    {
                        Reply(clientId, $"No skills known for player #{target}.");
                        return;
                    }

                    string change = command.Amount > 0f ? $"Gave {command.Amount:0} kcal of experience to" : $"Took {-command.Amount:0} kcal of experience from";
                    Reply(clientId, $"{change} {whose} {skill.Name}: {progress.Xp:0} / {skill.MaxXp:0} kcal, tier {SkillRules.OpenTiers(skill, progress)}, "
                        + $"{SkillRules.PointsLeft(skill, progress)} points left.");
                    if (target != clientId) Reply(target, $"Player #{clientId} changed your {skill.Name} experience by {command.Amount:0} kcal.");
                    break;

                case CommandKind.SkillReset:
                    int forgotten = skillSync.Reset(target, skill);
                    if (forgotten < 0)
                    {
                        Reply(clientId, $"No skills known for player #{target}.");
                        return;
                    }

                    string what = skill != null ? $"{whose} {skill.Name}" : $"{whose} skills";
                    Reply(clientId, forgotten == 0 ? $"Nothing to reset: {what} had no experience." : $"Reset {what}: no experience, no upgrades, locked until practised again.");
                    if (target != clientId && forgotten > 0) Reply(target, $"Player #{clientId} reset {(skill != null ? "your " + skill.Name : "your skills")}.");
                    break;
            }
        }

        // Items into a player's bag, what fits (the carrying limits hold); the item named in English or
        // in the server's language.
        private void Give(ulong clientId, Command command)
        {
            ulong target = command.Player < 0 ? clientId : (ulong)command.Player;
            if (!networkManager.ConnectedClients.ContainsKey(target))
            {
                Reply(clientId, $"There is no player #{command.Player}. /players lists them.");
                return;
            }

            if (!TryFindItem(command.Name, out int item))
            {
                Reply(clientId, $"There is no item called '{command.Name}'. Write its name as the inventory shows it, for instance /give oak wood 20.");
                return;
            }

            string name = EnglishNameOf(item);
            int given = inventorySync.Give(target, item, command.Count);
            string whose = target == clientId ? "your" : $"player #{target}'s";
            if (given == 0)
            {
                Reply(clientId, $"No room for {name} in {whose} bag (40 blocks, 30 kg).");
                return;
            }

            Reply(clientId, given == command.Count
                ? $"Gave {given} × {name} into {whose} bag."
                : $"Gave {given} × {name} into {whose} bag: no room for more.");
            if (target != clientId) Reply(target, $"Player #{clientId} gave you {given} × {name}.");
        }

        private bool TryFindItem(string normalisedName, out int found)
        {
            foreach (int item in ItemCatalog.AllItems(ecosystemSync))
            {
                if (Command.Normalise(EnglishNameOf(item)) == normalisedName || Command.Normalise(ItemCatalog.NameOf(item, ecosystemSync)) == normalisedName)
                {
                    found = item;
                    return true;
                }
            }

            found = Items.None;
            return false;
        }

        // An item's name in English, which the server answers in.
        private string EnglishNameOf(int item)
        {
            if (Items.IsSeed(item)) return $"{ecosystemSync.SpeciesName(false, Items.SeedSpecies(item))} seeds";
            if (Items.IsWood(item)) return $"{ecosystemSync.SpeciesName(false, Items.WoodSpecies(item))} wood";
            if (Items.IsProduce(item)) return EcosystemSync.DisplayName(ecosystemSync.ProduceName(Items.ProduceSpecies(item)));
            if (Items.IsCarcass(item)) return $"{ecosystemSync.SpeciesName(true, Items.CarcassSpecies(item))} carcass";
            if (item > 0 && item <= ushort.MaxValue && WoodBlocks.IsWoodBlock((ushort)item))
            {
                string wood = ecosystemSync.SpeciesName(false, WoodBlocks.SpeciesOf((ushort)item));
                return WoodBlocks.IsLog((ushort)item) ? $"{wood} log" : $"{wood} planks";
            }

            return Items.NameOf(item);
        }

        private string PlayerList(ulong clientId)
        {
            var text = new StringBuilder("Players:");
            foreach (NetworkClient client in networkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;

                Vector3 p = client.PlayerObject.transform.position;
                text.Append($"  #{client.ClientId} at {Mathf.FloorToInt(p.x)} {Mathf.FloorToInt(p.y)} {Mathf.FloorToInt(p.z)}");
                if (client.ClientId == clientId) text.Append(" (you)");
                text.Append(';');
            }

            return text.ToString().TrimEnd(';');
        }

        private void TeleportToPoint(ulong clientId, Command command)
        {
            World world = worldSync.World;
            if (world == null) return;

            if (!world.InBounds(command.X, 0, command.Z))
            {
                Reply(clientId, $"That is outside the world: x and z go from 0 to {world.SizeX - 1} and {world.SizeZ - 1}.");
                return;
            }

            // Without a height, on top of the column, water included (the player then swims at the surface).
            int y = command.Y ?? world.GetTopHeight(command.X, command.Z);
            y = Mathf.Clamp(y, 1, world.SizeY);
            Vector3 arrival = FreeSpaceAt(world, new Vector3(command.X + 0.5f, y, command.Z + 0.5f));
            SendTeleport(clientId, arrival);
            Reply(clientId, $"Teleported to {command.X} {Mathf.FloorToInt(arrival.y)} {command.Z}.");
        }

        private void TeleportToPlayer(ulong clientId, int number)
        {
            World world = worldSync.World;
            if (world == null) return;

            if (number < 0 || !networkManager.ConnectedClients.TryGetValue((ulong)number, out NetworkClient target) || target.PlayerObject == null)
            {
                Reply(clientId, $"There is no player #{number}. /players lists them.");
                return;
            }

            if ((ulong)number == clientId)
            {
                Reply(clientId, "That is you.");
                return;
            }

            SendTeleport(clientId, FreeSpaceAt(world, target.PlayerObject.transform.position));
            Reply(clientId, $"Teleported to player #{number}.");
        }

        private static Vector3 FreeSpaceAt(World world, Vector3 position)
        {
            return VoxelCollision.RaiseToFreeSpace(world, position.ToNumerics(), PlayerRules.HalfWidth, PlayerRules.Height).ToUnity();
        }

        private void Spawn(ulong clientId, Command command, int aimX, int aimZ)
        {
            if (!ecosystemSync.TryFindSpecies(command.Name, out bool isAnimal, out int index))
            {
                Reply(clientId, $"There is no animal or plant called '{command.Name}'. {ecosystemSync.SpeciesList()}");
                return;
            }

            // Without a column from the client, at the player's feet.
            if (aimX < 0 && networkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) && client.PlayerObject != null)
            {
                Vector3 p = client.PlayerObject.transform.position;
                aimX = Mathf.FloorToInt(p.x);
                aimZ = Mathf.FloorToInt(p.z);
            }

            // Not on someone else's land.
            if (!claimSync.Check(clientId, aimX, aimZ)) return;

            string name = ecosystemSync.SpeciesName(isAnimal, index);
            int placed = ecosystemSync.Spawn(isAnimal, index, command.Count, aimX, aimZ);
            if (placed == 0)
            {
                string why = isAnimal ? "where it can stand (land, water or shore, by species)" : "of its own ground (grass or dirt for most, sand for cacti, the water's edge for reeds, willows and cypresses, water one block deep for lilies)";
                Reply(clientId, $"No room for {name} here: it needs a free column {why}.");
            }
            else
            {
                Reply(clientId, placed == command.Count ? $"Spawned {placed} × {name}." : $"Spawned {placed} × {name} (no room for more nearby).");
            }
        }

        // Server side: the answer goes to the player who sent the command.
        private void Reply(ulong clientId, string text)
        {
            if (networkManager.IsClient && clientId == networkManager.LocalClientId)
            {
                Replied?.Invoke(text);
                return;
            }

            using (var writer = new FastBufferWriter(256, Allocator.Temp, 8192))
            {
                writer.WriteValueSafe(text);
                Messaging.SendNamedMessage(ReplyMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void SendTeleport(ulong clientId, Vector3 position)
        {
            if (networkManager.IsClient && clientId == networkManager.LocalClientId)
            {
                ApplyTeleport(position);
                return;
            }

            using (var writer = new FastBufferWriter(16, Allocator.Temp))
            {
                writer.WriteValueSafe(position);
                Messaging.SendNamedMessage(TeleportMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        // Flight is the player's own machine's (it moves its body): the server only passes /fly on.
        private void SendFly(ulong clientId, int mode)
        {
            if (networkManager.IsClient && clientId == networkManager.LocalClientId)
            {
                ApplyFly(mode);
                return;
            }

            using (var writer = new FastBufferWriter(sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(mode);
                Messaging.SendNamedMessage(FlyMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void OnFly(ulong senderId, FastBufferReader reader)
        {
            if (!clientRunning || senderId != NetworkManager.ServerClientId) return;

            reader.ReadValueSafe(out int mode);
            ApplyFly(mode);
        }

        private void ApplyFly(int mode)
        {
            NetworkObject player = networkManager.SpawnManager?.GetLocalPlayerObject();
            if (player == null || !player.TryGetComponent(out PlayerController controller)) return;

            bool allowed = controller.AllowFlight(mode < 0 ? (bool?)null : mode == 1);
            Replied?.Invoke(allowed
                ? "Flight on: you are flying. Space goes up, Shift down; double Space lands or takes off again."
                : "Flight off.");
        }

        private void OnReply(ulong senderId, FastBufferReader reader)
        {
            if (!clientRunning || senderId != NetworkManager.ServerClientId) return;

            reader.ReadValueSafe(out string text);
            Replied?.Invoke(text);
        }

        private void OnTeleport(ulong senderId, FastBufferReader reader)
        {
            if (!clientRunning || senderId != NetworkManager.ServerClientId) return;

            reader.ReadValueSafe(out Vector3 position);
            ApplyTeleport(position);
        }

        private void ApplyTeleport(Vector3 position)
        {
            NetworkObject player = networkManager.SpawnManager?.GetLocalPlayerObject();
            if (player != null && player.TryGetComponent(out PlayerController controller)) controller.Teleport(position);
        }
    }
}
