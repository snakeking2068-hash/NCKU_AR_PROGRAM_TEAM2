using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Separates native path simulation from PortalStage's visual flight overlay.
/// Native controllers keep their state and Animator; each Update restores their
/// last simulated pose before they run, so portal rotations never feed back.
/// </summary>
[DefaultExecutionOrder(-25)]
public sealed class PortalFlockAdapter : MonoBehaviour
{
    private sealed class Pose
    {
        public Transform bird;
        public Vector3 position, scale;
        public Quaternion rotation;
        public Animator[] animators;
        public float[] animationSpeeds;
    }

    private readonly List<Pose> poses = new List<Pose>();
    private readonly List<Transform> birds = new List<Transform>();
    private FlockController legacy;
    private float nextCollectionTime;
    private bool mobileAnimationCulling;

    public void EnableMobileAnimationCulling()
    {
        mobileAnimationCulling = true;
        foreach (Pose pose in poses)
            foreach (Animator animator in pose.animators)
                if (animator != null) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    }
    public IReadOnlyList<Transform> Birds => birds;
    public float AreaScale { get; set; } = 1f;
    public bool IsPortalControlled { get; set; }
    public bool IsInTransit { get; set; }

    private void Awake() { legacy = GetComponent<FlockController>(); }

    private void Update()
    {
        if (legacy != null) return;
        foreach (Pose pose in poses)
        {
            if (pose.bird == null) continue;
            pose.bird.localPosition = pose.position;
            pose.bird.localRotation = pose.rotation;
            pose.bird.localScale = pose.scale;
            for (int i = 0; i < pose.animators.Length; i++)
                if (pose.animators[i] != null) pose.animators[i].speed = pose.animationSpeeds[i];
        }
    }

    private void LateUpdate()
    {
        // Native Start spawns a fixed population. Avoid allocating and walking
        // every model hierarchy each frame once that population is collected.
        if (!mobileAnimationCulling || poses.Count == 0 || Time.unscaledTime >= nextCollectionTime)
        {
            Collect();
            nextCollectionTime = Time.unscaledTime + 0.5f;
        }
        if (legacy != null) return;
        foreach (Pose pose in poses)
        {
            if (pose.bird == null) continue;
            pose.position = pose.bird.localPosition;
            pose.rotation = pose.bird.localRotation;
            pose.bird.localScale = pose.scale / Mathf.Max(0.001f, AreaScale);
            for (int i = 0; i < pose.animators.Length; i++)
            {
                if (pose.animators[i] == null) continue;
                pose.animationSpeeds[i] = pose.animators[i].speed;
                if (IsInTransit) pose.animators[i].speed = 1f;
            }
        }
    }

    private void Collect()
    {
        if (legacy != null)
        {
            foreach (Transform bird in transform) Add(bird);
            return;
        }
        foreach (MonoBehaviour motion in GetComponentsInChildren<MonoBehaviour>())
        {
            if (!(motion is 八色鳥_路徑) && !(motion is 黑面琵鷺_路線) && !(motion is 蒼鷺_路徑)) continue;
            // Activity markers are also children; only generated model roots
            // contain Animator components. Do not move the landing nodes.
            foreach (Transform bird in motion.transform)
                if (bird.GetComponentInChildren<Animator>(true) != null) Add(bird);
        }
    }

    private void Add(Transform bird)
    {
        if (birds.Contains(bird)) return;
        birds.Add(bird);
        var animators = bird.GetComponentsInChildren<Animator>(true);
        var speeds = new float[animators.Length];
        for (int i = 0; i < animators.Length; i++)
        {
            speeds[i] = animators[i].speed;
            animators[i].cullingMode = mobileAnimationCulling ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.AlwaysAnimate;
        }
        poses.Add(new Pose { bird = bird, position = bird.localPosition,
            rotation = bird.localRotation, scale = bird.localScale,
            animators = animators, animationSpeeds = speeds });
    }

    public Vector3 GetBaseScale(Transform bird)
    {
        foreach (Pose pose in poses) if (pose.bird == bird) return pose.scale;
        return bird.localScale;
    }
}
