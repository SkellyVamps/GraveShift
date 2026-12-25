// SPDX-License-Identifier: MIT

namespace Content.Shared.Speech
{
    public sealed class SpeakAttemptEvent : EntityEventArgs, ICancellableEvent
    {
        /// <inheritdoc/>
        public bool Cancelled { get; set; }

        /// <inheritdoc/>
        public void Cancel() => Cancelled = true;

        /// <inheritdoc/>
        public void Uncancel() => Cancelled = false;

        public SpeakAttemptEvent(EntityUid uid)
        {
            Uid = uid;
        }

        public EntityUid Uid { get; }
    }
}
