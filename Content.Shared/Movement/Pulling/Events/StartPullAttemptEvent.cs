// SPDX-License-Identifier: MIT

namespace Content.Shared.Pulling.Events
{
    /// <summary>
    ///     Directed event raised on the puller to see if it can start pulling something.
    /// </summary>
    public sealed class StartPullAttemptEvent : EntityEventArgs, ICancellableEvent
    {
        /// <inheritdoc/>
        public bool Cancelled { get; set; }

        /// <inheritdoc/>
        public void Cancel() => Cancelled = true;

        public StartPullAttemptEvent(EntityUid puller, EntityUid pulled)
        {
            Puller = puller;
            Pulled = pulled;
        }

        public EntityUid Puller { get; }
        public EntityUid Pulled { get; }
    }
}
