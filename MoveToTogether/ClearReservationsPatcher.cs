using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MoveToTogether
{
    /// <summary>
    ///     The vanilla fetch state calls <see cref="Pickupable.ClearReservations" /> on entry, which would kick out
    ///     the other duplicants sharing the pile. The call lives in a compiler-generated lambda, so it is located by
    ///     scanning the state machine's methods for that call and skipping the (otherwise empty) lambda.
    /// </summary>
    internal static class ClearReservationsPatcher
    {
        private const BindingFlags AllDeclared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                                 BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>Number of lambdas patched by <see cref="Apply" />; 0 means the vanilla call was not found.</summary>
        internal static int PatchedCount { get; private set; }

        public static void Apply(Harmony harmony)
        {
            var clear = AccessTools.Method(typeof(Pickupable), nameof(Pickupable.ClearReservations));
            var statesType = typeof(MovePickupableChore.States);
            var candidates = statesType.GetMethods(AllDeclared)
                .Concat(statesType.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
                    .SelectMany(t => t.GetMethods(AllDeclared)));

            var prefix = new HarmonyMethod(typeof(ClearReservationsPatcher), nameof(SkipOriginal));
            var patched = 0;
            foreach (var method in candidates)
            {
                if (method.IsAbstract || method.GetMethodBody() == null)
                {
                    continue;
                }

                if (PatchProcessor.ReadMethodBody(method).Any(i => Equals(i.Value, clear)))
                {
                    harmony.Patch(method, prefix);
                    patched++;
                }
            }

            PatchedCount = patched;
            if (patched == 0)
            {
                Debug.LogWarning("[MoveToTogether] Could not find the ClearReservations call in MovePickupableChore.");
            }
        }

        private static bool SkipOriginal()
        {
            return false;
        }
    }
}
