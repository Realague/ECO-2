using UnityEngine;
using Voxel.Core;

namespace Voxel.Client
{
    // Hunting's Tracker (SkillInteractions.Tracker): the animal the local player last hit with an
    // arrow, for TrackSeconds while it is shown, else, with the bow in hand, the one under the
    // crosshair within AimRange, gets a halo (the PickupHalo on this object, drawn through
    // everything so it can be followed behind the relief). Display only, this machine's own.
    [RequireComponent(typeof(PickupHalo))]
    public sealed class HuntTracker : MonoBehaviour
    {
        public const float TrackSeconds = 20f;
        public const float AimRange = 64f;

        [SerializeField] private EcosystemSync ecosystemSync;
        [SerializeField] private BowSync bowSync;
        [SerializeField] private SkillSync skillSync;
        [SerializeField] private HotbarHud hotbar;
        [SerializeField] private WorldSync worldSync;

        private PickupHalo halo;

        private void Awake()
        {
            halo = GetComponent<PickupHalo>();
            if (Application.isBatchMode) enabled = false;
        }

        private void LateUpdate()
        {
            AnimalViews animals = ecosystemSync != null ? ecosystemSync.AnimalViews : null;
            if (animals == null) return;

            int target = Target(animals);
            // The views keep where they drew this animal (the halo follows from the next frame).
            animals.TrackedAnimal = target;
            if (target != 0) animals.CollectAnimalParts(target, halo.Parts);
        }

        private int Target(AnimalViews animals)
        {
            if (skillSync == null || !skillSync.LocalHas(SkillBonusKind.Interaction, SkillInteractions.Tracker)) return 0;

            if (bowSync != null && bowSync.LastHitAnimal != 0 && Time.time - bowSync.LastHitTime < TrackSeconds && animals.IsShown(bowSync.LastHitAnimal))
            {
                return bowSync.LastHitAnimal;
            }

            Camera eye = Camera.main;
            if (hotbar == null || hotbar.SelectedItem != Items.Bow || eye == null || UnityEngine.Cursor.lockState != CursorLockMode.Locked) return 0;

            // Up to the first block in the way: an animal behind a hill is not aimed at.
            Vector3 from = eye.transform.position;
            float range = AimRange;
            World world = worldSync != null ? worldSync.World : null;
            if (world != null && VoxelRaycast.Cast(world, from.ToNumerics(), eye.transform.forward.ToNumerics(), AimRange, out VoxelHit hit)) range = hit.Distance;
            return animals.TryHitArrow(from, from + eye.transform.forward * range, Anywhere, out int animalId, out _, out _, out _) ? animalId : 0;
        }

        private static readonly System.Func<int, int, bool> Anywhere = (x, z) => true;
    }
}
