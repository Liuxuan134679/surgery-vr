using Autohand;
using UnityEngine;

namespace ShuQi.VR
{
    // S09 术前体表教学标记笔（非无菌阶段床旁使用，复用 AutoHand 近距抓取）。
    [RequireComponent(typeof(Grabbable), typeof(Rigidbody))]
    public sealed class SkinMarkerPen : MonoBehaviour
    {
        public Transform home;
        public Transform penTip;
        public Renderer standRing;

        public Grabbable Grab { get; private set; }
        public Rigidbody Body { get; private set; }
        public bool IsHeld => Grab && (Grab.IsHeld() || Grab.beingGrabbed);
        public bool AtStand { get; private set; }

        static readonly Color RingIdle=new Color(.04f,.46f,.48f), RingHeld=new Color(.82f,.56f,.16f), RingPlaced=new Color(.18f,.68f,.56f);

        void Awake()
        {
            Grab=GetComponent<Grabbable>();
            Body=GetComponent<Rigidbody>();
        }

        void Update()
        {
            if(!home || HallRigUI.GameplayPaused) return;
            bool near=Vector3.Distance(transform.position,home.position)<.14f;
            bool resting=!IsHeld && Body && Body.velocity.magnitude<.15f && Body.angularVelocity.magnitude<1f;
            AtStand=near && resting;
            if(standRing && standRing.sharedMaterial)
                standRing.material.color=IsHeld?RingHeld:AtStand?RingPlaced:RingIdle;
        }

        void OnDestroy()
        {
            if(standRing)
            {
                var inst=standRing.material;
                if(inst) Destroy(inst);
            }
        }

        public Hand HoldingHand
        {
            get
            {
                if(!Grab) Grab=GetComponent<Grabbable>();
                var list=Grab?Grab.GetHeldBy():null;
                return list!=null && list.Count>0?list[0]:null;
            }
        }

        public bool ReturnToStand()
        {
            if(!Grab) Grab=GetComponent<Grabbable>();
            if(!Body) Body=GetComponent<Rigidbody>();
            if(!home || IsHeld) return false;
            Body.useGravity=true;
            Body.isKinematic=false;
            transform.SetPositionAndRotation(home.position,home.rotation);
            Body.position=home.position;
            Body.rotation=home.rotation;
            Body.velocity=Body.angularVelocity=Vector3.zero;
            Physics.SyncTransforms();
            AtStand=true;
            return true;
        }
    }
}
