using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

public sealed class AulaInput
{
    public struct Hand
    {
        public bool tracked, pinch, pressed;
        public Vector3 point, palm, forward;
        public bool menuTracked, menuPinch, menuPressed;
        public Ray menuRay;

        public void Set(bool valid, Vector3 tip, Vector3 wrist, Vector3 aim, float gap)
        {
            bool old = pinch;
            tracked = valid;
            pinch = valid && gap < (old ? .032f : .022f);
            pressed = pinch && !old;
            point = tip;
            palm = wrist;
            forward = aim;
        }

        public void SetMenu(bool valid,bool pinching,Ray ray)
        {
            menuPressed=valid && pinching && !menuPinch;
            menuTracked=valid;
            menuPinch=valid && pinching;
            menuRay=ray;
        }
    }

    readonly List<XRHandSubsystem> subsystems = new();
    XRHandSubsystem subsystem;
    int lastTracking = -1;
    public Hand left, right;
    public Camera Camera { get; set; }

    public void Read(bool simulation)
    {
        if (simulation)
        {
            var mouse = Mouse.current;
            Vector2 position = mouse != null ? mouse.position.ReadValue() : new Vector2(Screen.width / 2f, Screen.height / 2f);
            var ray = Camera.ScreenPointToRay(position);
            right.Set(true, ray.GetPoint(.55f), ray.GetPoint(.38f), ray.direction, mouse != null && mouse.leftButton.isPressed ? 0 : 1);
            left.Set(true, ray.GetPoint(.38f), ray.GetPoint(.32f), ray.direction, mouse != null && mouse.rightButton.isPressed ? 0 : 1);
            return;
        }

        if (subsystem == null || !subsystem.running)
        {
            SubsystemManager.GetSubsystems(subsystems);
            subsystem = subsystems.Find(item => item.running);
        }
        var space=Camera.transform.parent;
        ReadHand(ref left, subsystem?.leftHand ?? default, space);
        ReadHand(ref right, subsystem?.rightHand ?? default, space);
        ReadMenu(ref left, MetaAimHand.left, space);
        ReadMenu(ref right, MetaAimHand.right, space);
        int tracking = (subsystem?.running == true ? 4 : 0) |
            (left.menuTracked ? 1 : 0) | (right.menuTracked ? 2 : 0);
        if(tracking != lastTracking)
        {
            Debug.Log($"RASTRO_HANDS: subsystem={subsystem?.running == true} left={left.menuTracked} right={right.menuTracked}");
            lastTracking = tracking;
        }
    }

    static void ReadMenu(ref Hand state,MetaAimHand aim,Transform space)
    {
        if(aim != null && aim.isTracked.isPressed &&
           ((MetaAimFlags)aim.aimFlags.ReadValue() & MetaAimFlags.Valid)!=0)
        {
            var position=space.TransformPoint(aim.devicePosition.ReadValue());
            var direction=space.TransformDirection(aim.deviceRotation.ReadValue()*Vector3.forward);
            state.SetMenu(true,aim.indexPressed.isPressed||state.pinch,new Ray(position,direction));
        }
        else state.SetMenu(state.tracked,state.pinch,new Ray(state.palm,state.forward));
    }

    static void ReadHand(ref Hand state, XRHand hand, Transform space)
    {
        if (hand.isTracked && hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var tip)
            && hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb)
            && hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist)
            && hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var finger))
        {
            state.Set(true, space.TransformPoint((tip.position + thumb.position) / 2), space.TransformPoint(wrist.position),
                space.TransformDirection((finger.position - wrist.position).normalized), Vector3.Distance(tip.position, thumb.position));
            return;
        }
        state.Set(false, default, default, default, 1);
    }
}
