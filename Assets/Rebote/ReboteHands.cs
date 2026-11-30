using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.OpenXR.Features.Interactions;
using HandInteraction = UnityEngine.XR.OpenXR.Features.Interactions.HandInteractionProfile.HandInteraction;

public sealed class ReboteHands
{
    public struct Hand
    {
        public bool Tracked, Pinch, Pressed, Open;
        public PointerSource Pointer;
        public bool NativeAim => Pointer != PointerSource.None;
        public Vector3 Palm, Up, WristUp;
        public Ray Ray;
    }

    public enum PointerSource { None, OpenXR, Meta }

    sealed class PointerFilter
    {
        readonly Transform target;
        Transform stabilized;
        PointerSource source;

        public PointerFilter(Transform parent, string name)
        {
            target = ReboteStage.Group($"Entrada {name}", parent);
            stabilized = ReboteStage.Group($"Puntero {name}", parent);
        }

        public Ray Apply(PointerSource next, Vector3 position, Quaternion rotation)
        {
            target.SetLocalPositionAndRotation(position, rotation);
            if (source != next)
                stabilized.SetLocalPositionAndRotation(position, rotation);
            else
                // Unity XR Interaction Toolkit, Hands Interaction Demo defaults.
                XRTransformStabilizer.ApplyStabilization(ref stabilized, target, .25f, 20f,
                    Time.unscaledDeltaTime, useLocalSpace: true);
            source = next;
            return new Ray(stabilized.position, stabilized.forward);
        }

        public void Reset() => source = PointerSource.None;
    }

    readonly Transform space;
    readonly PointerFilter leftFilter, rightFilter;
    HandInteraction openLeft, openRight;
    readonly List<XRHandSubsystem> subsystems = new();
    XRHandSubsystem subsystem;
    int lastTracking = -1;
    public Hand Left, Right;

    public ReboteHands(Transform space)
    {
        this.space = space;
        leftFilter = new PointerFilter(space, "izquierdo");
        rightFilter = new PointerFilter(space, "derecho");
    }

    public void Update()
    {
        if (subsystem == null || !subsystem.running)
        {
            SubsystemManager.GetSubsystems(subsystems);
            subsystem = subsystems.Find(item => item.running);
        }
        if (openLeft == null || !openLeft.added)
            openLeft = InputSystem.GetDevice<HandInteraction>(CommonUsages.LeftHand);
        if (openRight == null || !openRight.added)
            openRight = InputSystem.GetDevice<HandInteraction>(CommonUsages.RightHand);
        Left = Read(subsystem?.leftHand ?? default, openLeft, MetaAimHand.left, leftFilter, Left, true);
        Right = Read(subsystem?.rightHand ?? default, openRight, MetaAimHand.right, rightFilter, Right, false);
        int tracking = (subsystem?.running == true ? 64 : 0) |
            (Left.Tracked ? 1 : 0) | (Right.Tracked ? 2 : 0) |
            ((int)Left.Pointer << 2) | ((int)Right.Pointer << 4);
        if (tracking != lastTracking)
        {
            Debug.Log($"REBOTE_HANDS provider={subsystem?.running == true} left={Left.Tracked} right={Right.Tracked} leftPointer={Left.Pointer} rightPointer={Right.Pointer}");
            lastTracking = tracking;
        }
    }

    static bool TryJoint(XRHand hand, XRHandJointID joint, out Pose pose)
    {
        pose = default;
        return hand.isTracked && hand.GetJoint(joint).TryGetPose(out pose);
    }

    Hand Read(XRHand hand, HandInteraction open, MetaAimHand aim, PointerFilter filter, Hand previous, bool left)
    {
        var openPose = open != null ? open.pointer.ReadValue() : default;
        bool openAim = open != null && openPose.isTracked &&
            (openPose.trackingState & (UnityEngine.XR.InputTrackingState.Position |
                UnityEngine.XR.InputTrackingState.Rotation)) ==
            (UnityEngine.XR.InputTrackingState.Position | UnityEngine.XR.InputTrackingState.Rotation);
        var flags = aim != null ? (MetaAimFlags)aim.aimFlags.ReadValue() : 0;
        bool metaAim = aim != null && aim.isTracked.isPressed && (flags & MetaAimFlags.Valid) != 0;
        bool systemGesture = (flags & MetaAimFlags.SystemGesture) != 0;
        var pointer = openAim ? PointerSource.OpenXR : metaAim ? PointerSource.Meta : PointerSource.None;

        bool hasWrist = TryJoint(hand, XRHandJointID.Wrist, out var wrist);
        bool hasIndex = TryJoint(hand, XRHandJointID.IndexTip, out var index);
        bool hasThumb = TryJoint(hand, XRHandJointID.ThumbTip, out var thumb);
        bool jointPinch = hasIndex && hasThumb &&
            Vector3.Distance(index.position, thumb.position) < (previous.Pinch ? .036f : .026f);

        bool hasBase = TryJoint(hand, XRHandJointID.IndexProximal, out var baseIndex);
        if (systemGesture || pointer == PointerSource.None && !hand.isTracked)
        {
            filter.Reset();
            return default;
        }

        bool pinch = openAim ? open.pointerActivated.isPressed || open.pinchTouched.isPressed || jointPinch :
            metaAim ? aim.indexPressed.isPressed || jointPinch : jointPinch;
        var ray = default(Ray);
        if (openAim) ray = filter.Apply(pointer, openPose.position, openPose.rotation);
        else if (metaAim) ray = filter.Apply(pointer, aim.devicePosition.ReadValue(), aim.deviceRotation.ReadValue());
        else filter.Reset();

        var state = new Hand
        {
            Tracked = true,
            Pointer = pointer,
            Pinch = pinch,
            Pressed = pinch && previous.Tracked && !previous.Pinch,
            WristUp = hasWrist ? space.TransformDirection(wrist.rotation * Vector3.up) : previous.WristUp,
            Ray = ray
        };
        if (hasWrist && hasBase && hasIndex &&
            TryJoint(hand, XRHandJointID.Palm, out var palm) &&
            TryJoint(hand, XRHandJointID.LittleProximal, out var baseLittle) &&
            TryJoint(hand, XRHandJointID.LittleTip, out var little))
        {
            var across = (baseIndex.position - baseLittle.position).normalized;
            var finger = (baseIndex.position - wrist.position).normalized;
            state.Palm = space.TransformPoint(palm.position);
            state.Up = space.TransformDirection(Vector3.Cross(across, finger).normalized * (left ? 1 : -1));
            state.Open = !pinch && Vector3.Distance(wrist.position, index.position) > .105f &&
                Vector3.Distance(wrist.position, little.position) > .083f;
        }
        return state;
    }
}
