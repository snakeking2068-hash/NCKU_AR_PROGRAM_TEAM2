using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Team2.Birding
{
    /// <summary>Stable content root; losing a tracked image never destroys this table.</summary>
    internal sealed class WatchingTable : System.IDisposable
    {
        internal Transform Root { get; }
        private readonly ARAnchorManager manager;
        private readonly bool useAnchor;
        private readonly float retrySeconds;
        private ARAnchor anchor;
        private bool pending, disposed, warned;
        private float nextAttempt;

        internal WatchingTable(ARAnchorManager anchors, Transform firstCard, bool useSpatialAnchor, float anchorRetrySeconds)
        {
            Root = new GameObject("B04 Stable Table").transform;
            // Same reference space as the card, without parenting to its transient trackable.
            Root.SetParent(firstCard.parent, false);
            Root.SetPositionAndRotation(firstCard.position, firstCard.rotation);
            manager = anchors;
            useAnchor = useSpatialAnchor;
            retrySeconds = Mathf.Max(0.1f, anchorRetrySeconds);
            if (useAnchor && manager == null)
                WarnOnce("請在 XR Origin 預先配置並指定 ARAnchorManager。");
            UpdateAnchor();
        }

        internal void UpdateAnchor()
        {
            if (disposed || Root == null || !useAnchor) return;
            if (anchor != null)
            {
                if (anchor.isActiveAndEnabled && anchor.trackingState == TrackingState.Tracking)
                    Root.SetPositionAndRotation(anchor.transform.position, anchor.transform.rotation);
                // A paused anchor keeps the last valid pose. A removed/destroyed anchor
                // compares null on a later frame, allowing a new anchor at that same pose.
                return;
            }
            if (!pending && Time.unscaledTime >= nextAttempt && manager != null &&
                manager.isActiveAndEnabled && manager.subsystem != null && manager.subsystem.running)
                CreateAnchor();
        }

        private async void CreateAnchor()
        {
            pending = true;
            try
            {
                var result = await manager.TryAddAnchorAsync(new Pose(Root.position, Root.rotation));
                if (disposed)
                {
                    RemoveAnchor(result.value);
                    return;
                }
                if (result.status.IsSuccess() && result.value != null) anchor = result.value;
                else WarnOnce(result.status.ToString());
            }
            catch (System.Exception error)
            {
                if (!disposed) WarnOnce(error.Message);
            }
            finally
            {
                pending = false;
                if (!disposed) nextAttempt = Time.unscaledTime + retrySeconds;
            }
        }

        private void WarnOnce(string reason)
        {
            if (warned) return;
            warned = true;
            Debug.LogWarning("空間錨點暫時無法建立；先保留最後有效座標。" + reason);
        }

        private void RemoveAnchor(ARAnchor value)
        {
            if (value == null) return;
            if (manager != null && manager.isActiveAndEnabled && manager.subsystem != null &&
                manager.subsystem.running && manager.TryRemoveAnchor(value)) return;
            Object.Destroy(value.gameObject);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            RemoveAnchor(anchor);
            anchor = null;
            if (Root != null)
            {
                Root.gameObject.SetActive(false);
                Object.Destroy(Root.gameObject);
            }
        }
    }
}
