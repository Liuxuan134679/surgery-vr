using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        public bool RecoveryConfirmed { get; private set; }
        public bool CanAskPatient { get; private set; }
        bool patientAnswered;
        Transform recoveryTray;
        Vector3 recoveryPickup,pronePosition;
        Quaternion proneRotation;
        float postureTime;
        string SupportName=>headSupportPlaced?"头部支撑垫":limbSupportPlaced?"前臂支撑垫":"下身盖布";

        void BeginRecovery()
        {
            ExpandedDrape.gameObject.SetActive(false);
            recoveryTray=Disc(fieldStand,"RecoveryTray",FieldTray+Vector3.up*.004f,.23f,Gold,"交接");
            OfferSupport();
        }

        void OfferSupport()
        {
            if(!headSupportPlaced && !limbSupportPlaced && !privacyCoverPlaced)
            {
                ActiveTool=null;
                recoveryTray.gameObject.SetActive(false);
                return;
            }
            // S10 吸附时已禁用刚体，先由护士将原件托到患者近侧，再交给玩家撤出。
            var socket=headSupportPlaced?headSupportSocket:limbSupportPlaced?limbSupportSocket:privacyCoverSocket;
            ActiveTool=headSupportPlaced?headSupport:limbSupportPlaced?limbSupport:foldedPrivacyCover;
            socket.Remove(ActiveTool);
            socket.StopHighlight();
            if(ActiveTool==foldedPrivacyCover)
            {
                var blanket=Instantiate(lowerBodyCoverExpanded,patientReferenceRoot);
                blanket.name="RecoveryBlanket";
                Tint(blanket.GetComponent<Renderer>(),new Color(.68f,.82f,.88f));
                lowerBodyCoverExpanded.SetActive(false);
            }
            ActiveTool.transform.localScale=headSupportPlaced?StowedHeadScale:limbSupportPlaced?StowedLimbScale:StowedCoverScale;
            ActiveTool.GetComponent<Renderer>().enabled=true;
            ActiveTool.GetComponent<Collider>().enabled=true;
            Tint(ActiveTool.GetComponent<Renderer>(),Mint);
            recoveryPickup=socket.transform.position;
            recoveryPickup.x=intake.bedsideStand.position.x+.36f;
            recoveryPickup.y=1.06f+bedHeightOffset;
            RecoveryResetPickup();
        }

        void RecoveryResetPickup()
        {
            Put(ActiveTool,recoveryPickup,Quaternion.identity);
            ActiveTool.body.useGravity=false;
        }

        void UpdateRecovery()
        {
            if(postureTransitioning)
            {
                postureTime+=Time.deltaTime;
                float t=Mathf.SmoothStep(0,1,postureTime/.45f);
                patientReferenceRoot.SetPositionAndRotation(
                    Vector3.Lerp(pronePosition,basePatientPos+Vector3.up*bedHeightOffset,t),
                    Quaternion.Slerp(proneRotation,basePatientRot,t));
                if(t<1) return;
                postureAdjusted=postureTransitioning=false;
                CanAskPatient=true;
                ShowPost();
                return;
            }
            if(!ActiveTool || ActiveTool.beingGrabbed) return;
            var hand=Holding(ActiveTool);
            if(!hand)
            {
                if(Vector3.Distance(ActiveTool.transform.position,recoveryPickup)>.035f) RecoveryResetPickup();
                return;
            }
            var delta=ActiveTool.transform.position-FieldTray;
            if(Mathf.Abs(delta.x)>.13f || Mathf.Abs(delta.z)>.16f || delta.y<.025f || delta.y>.14f) return;
            if(!intake.Record("S53","已亲手撤下并向护士交接"+SupportName,"交接")) return;
            if(headSupportPlaced) headSupportPlaced=false;
            else if(limbSupportPlaced) limbSupportPlaced=false;
            else privacyCoverPlaced=false;
            PulseHaptic(hand.left);
            ActiveTool.ForceHandsRelease();
            ActiveTool.gameObject.SetActive(false);
            intake.Nurse();
            OfferSupport();
            ShowPost();
        }

        void ResetObservation() => patientAnswered=false;

        void ChooseRecovery(int option)
        {
            if(postureTransitioning || HandsHoldingAnything()) return;
            if(ActiveTool)
            {
                RecoveryResetPickup();
                intake.Notice("护士    「我托住了"+SupportName+"，请您移至床旁台金色交接区。」");
                return;
            }
            if(!CanAskPatient)
            {
                if(!intake.Record("S53","护士接收双支撑与盖布，保持遮盖并协助切换休息体位","体位")) return;
                pronePosition=patientReferenceRoot.position;
                proneRotation=patientReferenceRoot.rotation;
                postureTime=0;
                postureTransitioning=true;
                intake.Nurse();
                intake.Notice("护士    「正在协助患者调整体位，请稍候。」");
                return;
            }
            if(!patientAnswered)
            {
                if(!intake.Record("S53","询问体位及感受，患者反馈目前舒适，未诉新的不适","问答")) return;
                patientAnswered=true;
                ShowPost();
                return;
            }
            if(!FinishStep("已恢复预设休息体位，患者反馈和模拟观察结果已核实")) return;
            RecoveryConfirmed=true;
            CurrentStage=Stage.S54;
            ShowPost();
        }

        void ShowRecovery()
        {
            if(ActiveTool)
                intake.Content("撤除支撑与盖布    "+(headSupportPlaced?1:limbSupportPlaced?2:3)+" / 3",
                    "护士已收起术巾，协助维持支撑和遮盖。\n请抓住床沿青色"+SupportName+"，送到右侧金色交接区。","握持到位后自动松手。","请护士重新托稳");
            else if(!CanAskPatient)
                intake.Content("与护士配合调整体位","两件支撑和原盖布已交接。\n护士已换上休息盖毯。","保持双手空闲。","请护士协助恢复体位");
            else if(!patientAnswered)
                intake.Content("观察患者状态","护士    「患者已调整好体位，可以回答问题。」","询问患者现在是否舒适、有无不适。","询问患者感受");
            else
                intake.Content("复核观察结果","患者    「现在很舒服，没有新的不适。」\n护士    「本轮模拟观察已达标。」","确认反馈后继续术后交代。","确认观察结果");
        }
    }
}
