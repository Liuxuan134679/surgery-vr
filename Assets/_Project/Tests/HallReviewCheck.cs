#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using ShuQi.VR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed partial class HallRuntimeCheck
{
    IEnumerator ReviewChecks()
    {
        var original=HallRecords.Records.Last();
        string snapshot=JsonUtility.ToJson(original);
        void Press(string key)
        {
            var button=Button(key);
            Check(button.isActiveAndEnabled && button.interactable,"Blocked "+key);
            button.onClick.Invoke();
        }
        stage="S62 category totals isolate practice, repeated stitches, skipped deep layer and S59 sign-off";
        var example=new TrainingRecord { practiceBatch=6 };
        void Entry(string step,string kind,string detail="") =>
            example.events.Add(new TrainingEvent { step=step,kind=kind,message=detail });
        Entry("S05","错误");
        Entry("S41","不适用");
        Entry("S42","完成","表层 1 A");
        Entry("S42","完成","表层 1 B");
        Entry("S42","完成","表层 2 A");
        Entry("S42","错误"); Entry("S42","异常"); Entry("S42","返工");
        Entry("S42","纠正"); Entry("S42","求助");
        var rows=TrainingSummary.Build(example,out bool skipped);
        var tools=rows[TrainingSummary.Category(42)];
        Check(skipped && rows.Sum(x=>x.required)==8 && rows.Sum(x=>x.done)==0 &&
            rows.Sum(x=>x.errors)==1 && tools.errors==1 && tools.issues==2 && tools.corrections==1 && tools.helps==1,
            "Mixed steps or repeated substeps in summary");
        Entry("S42","完成","表层 3 A");
        Check(TrainingSummary.Build(example,out _).Sum(x=>x.done)==1,"Three distinct stitches not counted");
        example.practiceBatch=7;
        Entry("S59","完成");
        Check(TrainingSummary.Build(example,out _).Sum(x=>x.done)==0,"Unsigned followup counted");
        Entry("S59","结束");
        Check(TrainingSummary.Build(example,out _).Sum(x=>x.done)==1,"Signed followup missing");
        Pass(stage);

        stage="S60 saved screenshots, actual AutoHand tool samples, replay and error navigation";
        var fromDisk=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json"))).records.Last();
        Check(fromDisk.id==original.id && fromDisk.checkpoints.Count==7,"Missing snapshots");
        Check(fromDisk.stepSeconds.Length==60 && fromDisk.stepSeconds[19]>0 && fromDisk.stepSeconds[59]>0,"Missing durations");
        Check(ReviewCapture.Read(fromDisk,"S59").Count>0 && fromDisk.events.Any(e=>e.step=="S59" && !string.IsNullOrEmpty(e.screenshot)),"Followup media missing");
        foreach(int batch in Enumerable.Range(1,7))
            Check(ProcedureCheckpoint.Find(fromDisk,batch)!=null,"Invalid saved checkpoint "+batch);
        var samples=ReviewCapture.Read(original,"S19");
        Check(samples.Count>2 && samples.Any(f=>f.mask>3) && samples.Any(f=>Vector3.Distance(samples[0].right,f.right)>.02f),"No real forceps movement");
        var legacy=new TrainingRecord { id="legacy" };
        Check(ProcedureCheckpoint.Find(legacy,1)==null && ReviewCapture.Photo(legacy,0)==null &&
            ReviewCapture.Read(legacy,"S19").Count==0,"Fabricated media or checkpoint");
        fromDisk.checkpoints[6].finalAudit="invalid";
        Check(ProcedureCheckpoint.Find(fromDisk,7)==null,"Invalid final count restored");
        yield return Click(Button("ReviewTab1"));
        yield return null;
        var shot=hall.detailPage.GetComponentInChildren<RawImage>();
        Check(shot && shot.texture && shot.texture.width==640,"Missing keyframe");
        Capture("review-frame",true);
        Press("NextProblem");
        Press("GoFollow");
        Press("LaterStep");
        Press("EarlierStep");
        for(int i=5;i<19;i++) Press("LaterStep");
        var active=hall.detailPage.GetComponentInChildren<ReviewTrace>();
        if(!active) Press("MediaMode");
        yield return new WaitForSeconds(.4f);
        var trace=hall.detailPage.GetComponentInChildren<ReviewTrace>();
        Check(trace && trace.Count>1 && trace.clock.text.Contains("秒"),"Missing movement trace");
        Press("Rewind"); Press("ChangeView");
        yield return new WaitForSeconds(.3f);
        Capture("review-motion-front");
        Press("ChangeView");
        trace.Seek(samples.First(f=>f.mask>3).time+2f);
        yield return null;
        Capture("review-motion");
        Check(trace.canvasRenderer.GetMesh()?.vertexCount>=104,"Motion markers missing from canvas");
        var image=new Texture2D(2,2);
        image.LoadImage(File.ReadAllBytes(Work+"/ui-review-motion.png"));
        bool visible=false;
        for(int x=442;x<678 && !visible;x++) for(int y=528;y<660;y++)
        {
            var c=image.GetPixel(x,y);
            if(c.r>.78f && c.g>.35f && c.b<.56f) { visible=true; break; }
        }
        Destroy(image);
        Check(visible,"No held instrument marker in rendered playback");
        Pass(stage);

        stage="S62 category summary, failed local save, retry and preserved record";
        Press("ReviewTab3");
        float old=original.elapsedSeconds;
        original.elapsedSeconds=-10;
        Press("ConfirmSave");
        Check(!Button("SummaryHome").interactable && !Button("SummaryQuit").interactable,"False save confirmation");
        original.elapsedSeconds=old;
        Press("ConfirmSave");
        Check(Button("SummaryHome").interactable && Button("SummaryQuit").interactable,"Blocked after save retry");
        Capture("summary",true);
        Press("SummaryHome");
        hall.ShowCase();
        Check(hall.detailScroll.viewport.gameObject.activeInHierarchy && !Button("ReviewTab0").gameObject.activeInHierarchy,"Review covered case");
        hall.ShowReview();
        Pass(stage);

        for(int batch=1;batch<=7;batch++)
        {
            stage="S61 batch "+batch+" fresh start and preserved source";
            yield return Click(Button("ReviewTab2"));
            if(batch>1) yield return Click(Button("SourceCase"));
            yield return Click(Button("Batch"+batch));
            if(batch==6) Capture("practice",true);
            yield return Click(Button("BeginBatch"));
            var point=ProcedureCheckpoint.Find(original,batch);
            Check(TrainingSession.Current && TrainingSession.Current.Source==original,"Incorrect source");
            var child=TrainingSession.Current.Record;
            Check(child.parentId==original.id && child.id!=original.id && child.mode==original.mode,"Practice identity incorrect");
            yield return WaitScene("小手术操作室");
            var ui=FindObjectOfType<ProcedureIntake>();
            Check(ui && !ui.Busy && ui.RecordingStep==point.First && !TrainingSession.Current.IsLoading,
                "Wrong entry "+point.First+" / "+ui?.RecordingStep+" "+ui?.note.text);
            var p=ui.preop;
            if(batch==5 || batch==6) CheckCart(ui);
            else CheckStation(batch==1?ui.chartStand:batch==3?p.preparationStand:ui.bedsideStand,ui.panel.transform);
            if(batch>=3) Check(p.SignInCompleted && p.AllSignInItemsValid && p.PackSerial==point.pack && p.inkTrail.positionCount==point.ink.Length,
                "Missing sign-in prerequisites "+p.SignInCompleted+" "+p.PackSerial+"/"+point.pack+" ink "+p.inkTrail.positionCount+"/"+point.ink.Length+
                " "+string.Join(" ",Enumerable.Range(0,5).Select(i=>p.GetSignInPrereqError(i,out _)))+" panel "+ui.description.text);
            CheckGloveModels(ui);
            if(batch>=4) Check(p.S19Ready && p.Counted==9,"Invalid inventory");
            if(batch>=5) Check(p.TimeOutConfirmed && p.ExpandedDrape && p.SyringeDisposed,"Invalid field");
            if(batch>=6) Check(p.LockedBlade && p.SentForReview && p.SpecimenId=="SP-"+original.id && p.Detached && !p.CountBlocked,"Invalid wound or sample");
            if(batch==7) Check(p.SkinDone==3 && p.ReturnedCount==point.needles.Length && p.DeepDone==point.deep,"Missing sutures");
            yield return CheckArrivalInput("S61 -> "+point.First);
            Capture("restore-"+batch,true);
            yield return PressButton(ui.actions.First(b=>b.isActiveAndEnabled && b.interactable));
            if(batch==1)
            {
                void Tap(string label)=>Action(ui,label).onClick.Invoke();
                Tap("选择本例目标"); Tap("切除上背部肿物"); Tap("前往床旁");
                yield return new WaitForSeconds(.95f);
                Tap("请说出姓名和生日"); Tap("读取患者腕带");
                for(int i=0;i<4;i++) Tap("信息一致");
                Tap("读回并请护士确认");
            }
            else if(batch==7) yield return CheckPost();
            else
            {
                rig.Pause();
                yield return null;
                yield return PressButton(rig.returnButton);
                Check(TrainingSession.Current.IsLoading,"Pause menu did not start the return");
                left.primary2DAxis=Vector2.down; Queue();
            }
            yield return WaitScene("学习大厅");
            Check(!TrainingSession.Current && hall.detailPage.activeSelf && HallRecords.Records.Last().id==child.id,"No return to review");
            CheckStation(hall.spawn,hall.uiRoot);
            yield return CheckArrivalInput("S61 batch "+batch+" -> hall");
            yield return Click(Button("ReviewTab0"));
            bool completed=batch==1 || batch==7;
            Check(child.status==(completed?"练习完成":"未完成（返回大厅）") && !child.events.Any(e=>e.step=="S07" && batch==1),"Invalid practice completion");
            Check(ProcedureCheckpoint.Find(child,1)==null && JsonUtility.ToJson(original)==snapshot,"Original overwritten or child unlocked");
            Pass("S61 "+point.Range+" restored, "+child.status);
        }
    }

    IEnumerator WaitScene(string scene)
    {
        float end=Time.realtimeSinceStartup+12;
        while(SceneManager.GetActiveScene().name!=scene && Time.realtimeSinceStartup<end) yield return null;
        Check(SceneManager.GetActiveScene().name==scene,"No transition to "+scene);
        if(scene=="学习大厅" && left.primary2DAxis!=Vector2.zero)
        {
            yield return new WaitForSeconds(.4f);
            var arriving=FindObjectOfType<HallRigUI>();
            Check(arriving.TrackingSuspended && !arriving.player.useMovement && !arriving.pointer.enabled,
                "Stick held during return bypassed the release guard");
        }
        yield return FindRig();
        yield return new WaitForSeconds(.45f);
    }
}
#endif
