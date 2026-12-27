#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using ShuQi.VR;
using UnityEngine;

public sealed partial class HallRuntimeCheck
{
    IEnumerator CheckDistress()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var before=ui.preop.CurrentStage;
        var cfg=ui.postop;
        cfg.unresolved=true;
        if(before==PreopCheck.Stage.S53) cfg.distressAtRecovery=true;
        if(before==PreopCheck.Stage.S56) cfg.distressAtTeachBack=true;
        if(before==PreopCheck.Stage.S58) cfg.distressAtExit=true;
        yield return null;
        yield return null;
        Check(ui.description.text.Contains("X13"),"Distress did not interrupt "+before);
        Action(ui,"呼叫指导").onClick.Invoke();
        Action(ui,"复核处理结果").onClick.Invoke();
        Check(ui.preop.CurrentStage==before && ui.note.text.Contains("保持暂停") && !ui.Session.Complete(),"Unresolved distress bypassed");
        cfg.unresolved=false;
        Action(ui,"复核处理结果").onClick.Invoke();
        Check(!ui.description.text.Contains("X13") && ui.preop.CurrentStage==before,"No new check after distress");
    }

    IEnumerator CheckRecovery()
    {
        stage="S53 AutoHand removal, preserved privacy, pose, distress and observation";
        var ui=FindObjectOfType<ProcedureIntake>();
        var p=ui.preop;
        var record=TrainingSession.Current.Record;
        var eye=rig.player.headCamera.transform;
        var before=eye.position;
        var patient=p.patientReferenceRoot;
        var start=patient.position;
        var patch=p.dressingAnchor.Find("Dressing");
        void Tap(string key)=>Action(ui,key).onClick.Invoke();
        Check(p.CurrentStage==PreopCheck.Stage.S53 && !ui.Busy && p.HandsClean && patch && !p.ExpandedDrape.gameObject.activeSelf,"Recovery entry");
        var local=patient.InverseTransformPoint(patch.position);
        Tap("请护士重新托稳");
        Check(!p.CanAskPatient && !p.RecoveryConfirmed,"Removal bypass");
        foreach(var item in new[]{p.headSupport,p.limbSupport,p.foldedPrivacyCover})
        {
            Check(item==p.ActiveTool && item.body && item.isGrabbable,"S10 support still locked "+item);
            yield return GripPrep(item);
            yield return MoveHeld(item,p.FieldTray+Vector3.up*.09f,Quaternion.identity);
            Grip(false,false);
            yield return new WaitForSeconds(.22f);
            Check(!item.gameObject.activeSelf && !item.IsHeld(),"Support not handed over "+item);
        }
        Check(!p.lowerBodyCoverExpanded.activeSelf && patient.Find("RecoveryBlanket").gameObject.activeInHierarchy &&
            record.events.Count(e=>e.step=="S53" && e.kind=="交接")==3,"Privacy or handoff record lost");
        Tap("请护士协助恢复体位");
        yield return new WaitForSeconds(.68f);
        Check(p.CanAskPatient && !p.postureTransitioning && !p.postureAdjusted && Vector3.Distance(before,eye.position)<.001f &&
            Vector3.Distance(patient.position,start+new Vector3(.022f,-.016f,-.014f))<.001f &&
            patch.gameObject.activeInHierarchy && Vector3.Distance(local,patient.InverseTransformPoint(patch.position))<.001f,"Recovery pose or dressing drift");
        yield return CheckDistress();
        Tap("询问患者感受");
        Capture("op-s53",true);
        float elapsed=record.elapsedSeconds;
        record.elapsedSeconds=-10;
        Tap("确认观察结果");
        Check(!p.RecoveryConfirmed && p.CurrentStage==PreopCheck.Stage.S53,"Recovery advanced despite failed save");
        record.elapsedSeconds=elapsed;
        Tap("确认观察结果");
        Check(p.RecoveryConfirmed && p.CurrentStage==PreopCheck.Stage.S54,"Missing observation");
        Pass(stage);
    }
}
#endif
