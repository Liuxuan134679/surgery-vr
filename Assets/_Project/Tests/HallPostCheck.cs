#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using ShuQi.VR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed partial class HallRuntimeCheck
{
    IEnumerator CheckPost()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var p=ui.preop;
        var session=ui.Session;
        var record=session.Record;
        var cfg=ui.postop;
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        void CheckFault(string code)
        {
            Check(ui.description.text.Contains(code),"Expected "+code+" "+ui.description.text);
            Tap("呼叫指导");
            Tap("复核处理结果");
        }

        stage="S47 to S48";
        Check(!session.LoadFollowup() && !session.Complete(),"Followup allowed before handoff");
        if(record.practiceBatch!=7)
        {
            Tap("继续 S48");
            yield return new WaitForSeconds(1.35f);
        }
        yield return CheckDressing();

        stage="S50 chart-linked sign out, missing item, X09/X10 and recheck";
        Tap("跳过本项");
        Check(Count("S50","读回")==0,"Sign out skip credited");
        cfg.countConflict=true;
        yield return new WaitForSeconds(.1f);
        CheckFault("X10");
        cfg.specimenConflict=true;
        Tap("读回并核对");
        CheckFault("X09");
        for(int i=0;i<5;i++)
        {
            Check(Count("S50","读回")==i,"Sign out count "+i+" "+ui.note.text);
            Tap("读回并核对");
        }
        Check(record.events.Any(e=>e.step=="S50" && e.message.Contains(p.SpecimenId.Substring(0,11))),"Missing specimen");
        Capture("op-s50",true);
        Tap("共同确认并交接");
        yield return new WaitForSeconds(1.35f);
        Check(Count("S50","完成")==1,"Sign out receipt missing");
        Pass(stage);

        yield return CheckHygiene();
        yield return CheckRecovery();

        stage="S54-S56 case-specific answers, distress, teach-back omission and correction";
        Check(ui.description.text.Contains(p.DressingName),"Missing dressing plan");
        Tap("讲解护理");
        Tap("略过问题");
        Tap("联系院方确认");
        Tap("说明复诊安排");
        Tap("现在就确定");
        Tap("待回报后向院方核对");
        yield return CheckDistress();
        Tap("讲解异常求助");
        Tap("知道了即可");
        cfg.missingTeachBack=true;
        Tap("邀请复述");
        Tap("直接通过");
        Check(Count("S56","完成")==0 && Count("S56","错误")==2,"Teach-back bypassed");
        Tap("补讲异常求助");
        Tap("邀请复述");
        Capture("op-s56",true);
        Check(Count("S56","复述")==2 && Count("S54","讲解")==1 && Count("S55","讲解")==1,"Repeated the wrong lesson");
        Tap("确认复述");
        yield return new WaitForSeconds(1.35f);
        Check(p.CurrentStage==PreopCheck.Stage.S57 && !ui.Busy,"Did not return to chart");
        CheckStation(ui.chartStand,ui.panel.transform);
        Pass(stage);

        stage="S57 record requires all fields, rejects real mismatch and failed submit";
        Tap("核对术式");
        Tap("提交记录");
        Check(Count("S57","完成")==0,"Partial chart submitted");
        string id=p.Specimen.name;
        p.Specimen.name="SP-invalid";
        Tap("核对送检");
        CheckFault("X09");
        Check(ui.note.text.Contains("不能继续"),"Real mismatch bypassed");
        p.Specimen.name=id;
        Tap("复核处理结果");
        Tap("核对送检");
        Tap("核对交代");
        Tap("核对术式");
        Capture("op-s57",true);
        float old=record.elapsedSeconds;
        record.elapsedSeconds=-10;
        Tap("提交记录");
        Check(!ui.Busy && Count("S57","完成")==0,"Failed chart save advanced");
        record.elapsedSeconds=old;
        Tap("提交记录");
        yield return new WaitForSeconds(1.35f);
        Check(p.CurrentStage==PreopCheck.Stage.S58 && !ui.Busy && record.events.Single(e=>e.step=="S57" && e.kind=="完成").message.Contains(id),"Missing S57 handoff");
        CheckStation(ui.exitStand,ui.panel.transform);
        Pass(stage);

        stage="S58 unresolved distress, failed handoff retry and unique exit";
        yield return CheckDistress();
        Capture("op-s58",true);
        old=record.elapsedSeconds;
        record.elapsedSeconds=-10;
        Tap("确认交接并复诊");
        Check(!session.IsLoading && session.Visit==null && Count("S58","完成")==0 && record.status=="进行中","Failed handoff left scene");
        record.elapsedSeconds=old;
        yield return PressButton(Action(ui,"确认交接并复诊"));
        Check(Count("S58","完成")==1 && record.status=="进行中","Premature completion");
        for(int i=48;i<=58;i++) Check(Count("S"+i,"完成")==1,"Missing/duplicate completion S"+i);
        Pass(stage);
        yield return CheckFollowup(record.id);
    }

    IEnumerator CheckFollowup(string id)
    {
        stage="S59 same case, report and specimen check, no early completion";
        float limit=Time.realtimeSinceStartup+15f;
        while(SceneManager.GetActiveScene().name!="复诊室" && Time.realtimeSinceStartup<limit) yield return null;
        Check(SceneManager.GetActiveScene().name=="复诊室","Followup load timeout");
        yield return FindRig();
        yield return new WaitForSeconds(.6f);
        var v=FindObjectOfType<FollowupVisit>();
        var sn=TrainingSession.Current;
        Check(v && sn && sn.Record.id==id && sn.Visit.specimenId=="SP-"+sn.Record.SpecimenOwner && !sn.Complete(),"Invalid transfer or direct completion");
        var record=sn.Record;
        Check(record.events.Count(e=>e.step==(record.practiceBatch==7?"S48":"S05") && e.kind=="场景")==1 &&
            record.events.Count(e=>e.step=="S59" && e.kind=="场景")==1,"Wrong arrival event");
        var canvas=v.transform.Find("FollowupBriefingPanel_LayoutPlaceholder/FollowupCanvas");
        CheckStation(v.transform.Find("D_PlayerStandpoints/Spawn_Followup"),canvas);
        yield return CheckArrivalInput("S58 -> S59, batch "+record.practiceBatch);
        Button Card(string label,int index=0)
        {
            var card=canvas.Find("ActionCard_"+index).GetComponent<Button>();
            var value=canvas.Find("ActionLabel_"+index).GetComponent<Text>().text;
            Check(card.gameObject.activeInHierarchy && value==label,"Expected "+label+" got "+value+" "+canvas.Find("Footer").GetComponent<Text>().text);
            return card;
        }
        void Tap(string label,int index=0)=>Card(label,index).onClick.Invoke();
        bool faults=sn.Visit.deep;
        v.reportMismatch=v.abnormalReport=faults;
        yield return PressButton(Card("查看报告"));
        Capture("review-report",true);
        if(faults)
        {
            v.unresolved=true;
            Tap("信息一致");
            Tap("请求指导");
            Check(!sn.Complete() && record.status=="进行中","Unresolved mismatch credited");
            v.unresolved=false;
            Tap("请求指导");
            Check(!v.reportMismatch && v.abnormalReport,"Correcting ID cleared independent result fault");
            Tap("请求复核",1);
            Tap("请求指导");
        }
        Tap("信息一致");
        Tap("说明结果");
        Check(!sn.Complete(),"No back review");
        Pass(stage);

        stage="S59 physical back position, patient answer, area ray, help and recheck";
        yield return PressButton(Card("换位复查"));
        yield return new WaitForSeconds(1.4f);
        var patch=v.transform.Find("B_BackExaminationArea/CarePlanLabel").GetComponent<Button>();
        var stand=v.transform.Find("D_PlayerStandpoints/Spawn_BackReview");
        CheckStation(stand,canvas);
        yield return CheckArrivalInput("S59 back, batch "+record.practiceBatch);
        var delta=rig.player.headCamera.transform.position-stand.position;
        Check(patch.gameObject.activeInHierarchy && new Vector2(delta.x,delta.z).magnitude<.25f,"Back station not reached");
        Tap("核对完成",1);
        Tap("询问感受");
        Tap("核对完成",1);
        Check(!sn.Complete(),"Skipped observation");
        Capture("review-back",true,lookAt:patch.transform);
        if(faults)
        {
            v.abnormalWound=true;
            patch.onClick.Invoke();
            v.unresolved=true;
            Tap("请求指导");
            Check(!sn.Complete(),"Unresolved wound credited");
            v.unresolved=false;
            Tap("请求指导");
            Tap("询问感受");
        }
        yield return PressButton(patch);
        Tap("核对完成",1);
        Check(!sn.Complete() && !patch.gameObject.activeSelf,"Plan omitted");
        Tap("说明随访安排");
        Pass(stage);

        stage="S59 rollback failed save, one persisted completion and automatic return";
        float old=record.elapsedSeconds;
        record.elapsedSeconds=-10;
        Tap("完成并返回");
        Check(record.status=="进行中" && !record.events.Any(e=>e.kind=="结束") && !sn.IsLoading,"Failed completion retained");
        record.elapsedSeconds=old;
        yield return PressButton(Card("完成并返回"));
        Check(sn.IsLoading && !sn.Complete(),"Repeated completion allowed");
        var saved=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json"))).records.Single(r=>r.id==id);
        Check(saved.status==(record.practiceBatch==7?"练习完成":"已完成") && saved.events.Count(e=>e.step=="S59" && e.kind=="结束")==1 &&
            saved.events.Any(e=>e.step=="S59" && e.kind=="核对" && e.message.Contains("SP-"+record.SpecimenOwner)),"Final record not persisted");
        File.WriteAllLines(Work+"/postop.txt",saved.events.Where(e=>string.CompareOrdinal(e.step,"S48")>=0).Select(e=>e.step+" "+e.kind+" "+e.message));
        Pass(stage);
    }
}
#endif
