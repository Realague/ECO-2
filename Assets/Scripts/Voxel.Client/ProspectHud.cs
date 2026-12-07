using UnityEngine;
using UnityEngine.UIElements;
using Voxel.Core;

namespace Voxel.Client
{
    // Mining's Prospection (SkillInteractions.Prospect): with a pickaxe in hand, the "prospect-panel"
    // box of Assets/UI/Hotbar.uxml, at the bottom right in place of the key hints (HudBanner hides
    // them meanwhile), lists the ores of the chunk column the player stands in (16 × 16 columns, the
    // whole height of the world): how many blocks hold each. Display only: worked out from this
    // machine's world, counted again when the player enters another chunk or a block changes in it.
    public class ProspectHud : MonoBehaviour
    {
        private const string HiddenClass = "hidden";

        [SerializeField] private UIDocument document;
        [SerializeField] private HotbarHud hotbar;
        [SerializeField] private SkillSync skillSync;
        [SerializeField] private WorldSync worldSync;
        [SerializeField] private EcosystemSync ecosystemSync;

        private InventoryScreen inventoryScreen;
        private VisualElement panel;
        private Label title;
        private VisualElement rows;
        private Label empty;

        private readonly int[] counts = new int[Ores.Count + 1];
        private World counted;
        private int chunkX = int.MinValue;
        private int chunkZ = int.MinValue;
        private bool dirty = true;

        // Whether the panel is shown now (the key hints make room for it).
        public bool Shown { get; private set; }

        private void Start()
        {
            if (Application.isBatchMode)
            {
                enabled = false;
                return;
            }

            inventoryScreen = FindAnyObjectByType<InventoryScreen>();
            VisualElement root = document.rootVisualElement;
            panel = root.Q("prospect-panel");
            title = root.Q<Label>("prospect-title");
            rows = root.Q("prospect-rows");
            empty = root.Q<Label>("prospect-empty");
            Loc.Changed += OnLanguageChanged;
        }

        private void OnDestroy()
        {
            Loc.Changed -= OnLanguageChanged;
            Watch(null);
        }

        private void OnLanguageChanged() => dirty = true;

        private void Update()
        {
            if (panel == null) return;

            World world = worldSync != null ? worldSync.World : null;
            Camera eye = Camera.main;
            bool windowOpen = (inventoryScreen != null && inventoryScreen.IsOpen) || StorageScreen.IsOpen;
            Shown = world != null && eye != null && !windowOpen
                && hotbar.SelectedItem == Items.Pickaxe
                && skillSync != null && skillSync.LocalHas(SkillBonusKind.Interaction, SkillInteractions.Prospect);
            panel.EnableInClassList(HiddenClass, !Shown);
            if (world != counted) Watch(world);
            if (!Shown) return;

            Vector3 at = eye.transform.position;
            int x = Mathf.Clamp(Mathf.FloorToInt(at.x), 0, world.SizeX - 1) >> Chunk.SizeBits;
            int z = Mathf.Clamp(Mathf.FloorToInt(at.z), 0, world.SizeZ - 1) >> Chunk.SizeBits;
            if (x != chunkX || z != chunkZ)
            {
                chunkX = x;
                chunkZ = z;
                dirty = true;
            }

            if (!dirty) return;

            dirty = false;
            Count(world);
            Refresh();
        }

        private void Watch(World world)
        {
            if (counted != null) counted.BlockChanged -= OnBlockChanged;
            counted = world;
            if (counted != null) counted.BlockChanged += OnBlockChanged;
            dirty = true;
        }

        private void OnBlockChanged(BlockPos pos, ushort previous, ushort block)
        {
            if (pos.X >> Chunk.SizeBits == chunkX && pos.Z >> Chunk.SizeBits == chunkZ && (Ores.HasOre(previous) || Ores.HasOre(block))) dirty = true;
        }

        // How many blocks of the chunk column hold each ore.
        private void Count(World world)
        {
            System.Array.Clear(counts, 0, counts.Length);
            for (int cy = 0; cy < world.ChunksY; cy++)
            {
                Chunk chunk = world.GetChunk(new ChunkCoord(chunkX, cy, chunkZ));
                if (chunk == null || chunk.IsEmpty) continue;

                for (int y = 0; y < Chunk.Size; y++)
                {
                    for (int z = 0; z < Chunk.Size; z++)
                    {
                        for (int x = 0; x < Chunk.Size; x++)
                        {
                            OreKind ore = Ores.OreOf(chunk.Get(x, y, z));
                            if (ore != OreKind.None) counts[(int)ore]++;
                        }
                    }
                }
            }
        }

        private void Refresh()
        {
            title.text = Loc.T("Prospection · chunk {0}, {1}", chunkX, chunkZ);
            rows.Clear();
            bool any = false;
            for (int ore = 1; ore < counts.Length; ore++)
            {
                if (counts[ore] == 0) continue;

                any = true;
                int item = Items.Ore((OreKind)ore);
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("prospect-row");
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("prospect-icon");
                Texture2D texture = ItemCatalog.IconOf(item, ecosystemSync);
                if (texture != null) icon.style.backgroundImage = texture;
                var name = new Label(ItemCatalog.NameOf(item, ecosystemSync)) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("prospect-name");
                var count = new Label(Loc.T("{0} blocks", counts[ore])) { pickingMode = PickingMode.Ignore };
                count.AddToClassList("prospect-count");
                row.Add(icon);
                row.Add(name);
                row.Add(count);
                rows.Add(row);
            }

            empty.text = Loc.T("No ore here");
            empty.EnableInClassList(HiddenClass, any);
        }
    }
}
