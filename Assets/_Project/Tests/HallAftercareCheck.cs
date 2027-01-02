#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using ShuQi.VR;
using UnityEngine;

public sealed partial class HallRuntimeCheck
{
    IEnumerator CheckDressing()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var p=ui.preop;
        var site=p.operationSiteRoot;
        var record=TrainingSession.Current.Record;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();

        stage="S48 four guided gauze contacts, skin review, no credit in air";
        Check(!ui.Busy && p.CurrentStage==PreopCheck.Stage.S48 && p.ActiveTool,"S48 entry failed");
        CheckStation(ui.bedsideStand,ui.panel.transform);
        Tap("确认皮肤");
        Check(p.CurrentStage==PreopCheck.Stage.S48,"Unclean skin accepted");
        var cloth=p.ActiveTool;
        yield return GripPrep(cloth);
        yield return MoveHeld(cloth,p.AftercareTarget+site.up*.17f,site.rotation);
        Check(p.AftercareCount==0,"Gauze credited in air");
        for(int i=0;i<4;i++)
        {
            var target=p.AftercareTarget;
            yield return MoveHeld(cloth,target+site.up*.028f,site.rotation);
            Check(p.AftercareCount==i+1,"Wipe failed "+i+" target "+target+" actual "+p.DressingTip+" "+ui.note.text);
        }
        yield return MoveHeld(cloth,p.FieldTray+Vector3.up*.094f,Quaternion.identity);
        yield return Drop(cloth);
        Tap("确认皮肤");
        Check(p.CurrentStage==PreopCheck.Stage.S49 && record.events.Count(e=>e.step=="S48" && e.kind=="清洁")==4,"Skin review failed");
        Pass(stage);

        stage="S49 oriented dressing and two manually grabbed tapes, retry after failed save";
        for(int i=0;i<3;i++)
        {
            Tap("确认敷料");
            Check(!p.DressingConfirmed && p.CurrentStage==PreopCheck.Stage.S49,"Premature fixation");
            var item=p.ActiveTool;
            yield return GripPrep(item);
            yield return MoveHeld(item,p.AftercareTarget+site.up*.10f,site.rotation);
            if(i==0)
            {
                yield return MoveHeld(item,p.AftercareTarget,site.rotation*Quaternion.Euler(0,0,180));
                Check(p.AftercareCount==0 && item.IsHeld(),"Inverted dressing accepted");
            }
            yield return MoveHeld(item,p.AftercareTarget,site.rotation);
            Grip(false,false);
            yield return new WaitForSeconds(.35f);
            Check(!item.IsHeld() && p.AftercareCount==i+1,"Missing fixation "+i+" "+ui.note.text);
        }
        Capture("op-s49",focus:site);
        float before=record.elapsedSeconds;
        record.elapsedSeconds=-10;
        Tap("确认敷料");
        Check(!p.DressingConfirmed && p.CurrentStage==PreopCheck.Stage.S49,"Failed dressing save advanced");
        record.elapsedSeconds=before;
        Tap("确认敷料");
        Check(p.CurrentStage==PreopCheck.Stage.S50 && p.DressingConfirmed && !string.IsNullOrEmpty(p.DressingName)
            && record.events.Single(e=>e.step=="S49" && e.kind=="完成").message.Contains(p.DressingName),"Dressing record missing");
        Pass(stage);
    }

    IEnumerator CheckHygiene()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var p=ui.preop;
        var record=TrainingSession.Current.Record;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        stage="S51 three closed units, wrong-slot return, sharps receipts preserved";
        Check(!ui.Busy && p.CurrentStage==PreopCheck.Stage.S51 && p.ActiveTool,"S51 entry failed");
        CheckCart(ui);
        var prior=TrainingSession.Current.BeforePractice;
        var needles=prior.events.Where(e=>e.kind=="锐器回收").Select(e=>e.message.Split(' ').Last()).ToArray();
        Capture("op-s51",true,lookAt:p.ActiveTool.transform);
        for(int i=-1;i<3;i++)
        {
            Tap("前往手卫生");
            Check(p.CurrentStage==PreopCheck.Stage.S51 && !p.SortedTools,"Accepted unfinished sort");
            var item=p.ActiveTool;
            yield return GripPrep(item);
            yield return MoveHeld(item,item.transform.position+Vector3.up*.15f,Quaternion.identity);
            yield return MoveHeld(item,p.TransferSlot(i<0?1:i)+Vector3.up*.044f,Quaternion.identity);
            Check(p.AftercareCount==Mathf.Max(0,i),"Counted while held");
            yield return Drop(item);
            Check(p.AftercareCount==i+1,"Sorting failed at "+i+" "+ui.note.text);
        }
        var receipts=record.events.Where(e=>e.step=="S51" && e.kind=="交接").ToList();
        Check(receipts.Count==3 && needles.Length==p.ReturnedCount && needles.All(id=>receipts[0].message.Contains(id))
            && record.events.Count(e=>e.kind=="锐器回收")== (record.practiceBatch==7?0:needles.Length),"Lost or duplicated sharps");
        Tap("前往手卫生");
        yield return new WaitForSeconds(1.35f);
        Check(!ui.Busy && p.CurrentStage==PreopCheck.Stage.S52 && p.SortedTools && p.BothGloved,"Missing transition to hygiene");
        CheckStation(ui.hygieneStand,ui.panel.transform);
        Pass(stage);

        stage="S52 side-specific glove removal, leave and re-enter both hygiene targets";
        var eye=rig.player.headCamera.transform;
        Vector3 Away(bool left)=>eye.position+eye.rotation*new Vector3(left?-.22f:.22f,-.24f,.28f);
        yield return Palm(true,Away(true));
        yield return Palm(false,Away(false));
        CheckGloveModels(ui);
        Capture("op-s52",true,lookAt:p.GloveTarget(0));
        for(int i=0;i<2;i++)
        {
            yield return Palm(i==0,p.GloveTarget(i).position);
            Check(!p.IsGloved(i) && (i==1 || p.IsGloved(1)),"Incorrect glove removal "+i+" "+ui.note.text);
            CheckGloveModels(ui);
        }
        Tap("返回床旁观察");
        Check(!p.HandsClean && p.CurrentStage==PreopCheck.Stage.S52,"Removing gloves bypassed hand hygiene");
        for(int i=0;i<2;i++)
        {
            yield return Palm(i==0,Away(i==0));
            yield return Palm(i==0,p.GloveTarget(i).position);
        }
        Check(record.events.Count(e=>e.step=="S52" && e.kind=="操作")==4,"Missing side or reused glove contact");
        yield return PressButton(Action(ui,"返回床旁观察"));
        yield return new WaitForSeconds(1.35f);
        Check(!ui.Busy && p.CurrentStage==PreopCheck.Stage.S53 && p.HandsClean,"Hygiene transition failed "+ui.note.text);
        CheckStation(ui.bedsideStand,ui.panel.transform);
        Pass(stage);
    }
}
#endif
