using System.Collections.Generic;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// Decoupled world-side interface for anything a zombie can grab in close quarters.
    /// <para>
    /// Allows <c>Coldfall.Agents</c> to initiate a grapple when an attack lands without ever
    /// referencing <c>Coldfall.Player</c> (preserving M2 exit criterion 2).
    /// </para>
    /// </summary>
    public interface IGrabbableTarget
    {
        /// <summary>Current world-space feet position of the target.</summary>
        Vector3 Position { get; }

        /// <summary>
        /// Attempts to grab this target. Sets <paramref name="shovedOff"/> true if the target
        /// countered the grab immediately with a defensive shove.
        /// </summary>
        bool TryReceiveGrab(ZombieFreezing freezing, bool isProneCrawler, out bool shovedOff);
    }

    /// <summary>
    /// World registry of active grabbable entities (the player in single-player; survivors in
    /// future co-op, docs/09, 9.9). Contains zero player-specific types.
    /// </summary>
    public static class GrappleWorldRegistry
    {
        private static readonly List<IGrabbableTarget> Targets = new List<IGrabbableTarget>();

        /// <summary>Registers a grabbable entity on enable.</summary>
        public static void Register(IGrabbableTarget target)
        {
            if (target != null && !Targets.Contains(target))
            {
                Targets.Add(target);
            }
        }

        /// <summary>Unregisters a grabbable entity on disable.</summary>
        public static void Unregister(IGrabbableTarget target)
        {
            Targets.Remove(target);
        }

        /// <summary>
        /// Attempts to grab any registered target within <paramref name="maxReachMetres"/> of
        /// <paramref name="attackerPosition"/>.
        /// </summary>
        public static bool TryGrabWithinRange(
            Vector3 attackerPosition,
            float maxReachMetres,
            ZombieFreezing freezing,
            bool isProneCrawler,
            out bool shovedOff)
        {
            shovedOff = false;
            var maxSq = maxReachMetres * maxReachMetres;

            for (var i = 0; i < Targets.Count; i++)
            {
                var target = Targets[i];
                if (target == null)
                {
                    continue;
                }

                var delta = target.Position - attackerPosition;
                delta.y = 0f;
                if (delta.sqrMagnitude <= maxSq)
                {
                    return target.TryReceiveGrab(freezing, isProneCrawler, out shovedOff);
                }
            }

            return false;
        }
    }
}
