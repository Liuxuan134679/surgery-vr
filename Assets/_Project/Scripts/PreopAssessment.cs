using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        Grabbable gauze,irrigator;
        Transform obscuring,sourceMark,rinseStream;
        bool rinsed,cavityChecked,initialCheck;
        public bool Bleeding { get; private set; }
        public bool Obscured { get; private set; }
        public bool Rinsed=>rinsed;
        int Sources=>CurrentStage==Stage.S37?2:1;
        public Vector3 DressingTip=>ActiveTool.transform.TransformPoint(0,ActiveTool==irrigator?-.074f:-.028f,0);
        Vector3 SourcePoint=>patch.TransformPoint(Contacts==0?-.017f:.017f,.024f,.019f);
        Vector3 ClearPoint=>patch.TransformPoint(0,.024f,-.02f);
        Vector3 AssessmentPoint=>CurrentStage==Stage.S38?patch.TransformPoint(0,.024f,0):
            Bleeding?SourcePoint:ClearPoint;

        void StartGauze()
        {
            if(!sourceMark)
            {
                sourceMark=Prop(patch,"Bleeding",SourcePoint,new Vector3(.015f,.004f,.015f),Red,PrimitiveType.Sphere);
                obscuring=Prop(patch,"ObstructedView",ClearPoint,new Vector3(.034f,.006f,.018f),new Color(.48f,.08f,.09f),PrimitiveType.Sphere);
            }
            if(CurrentStage==Stage.S37)
            {
                firstGauze=gauze;
                firstGauzeId=ledger[6].id;
                ledger[6].id+="-2";
                ledger[6].item.name=ledger[6].id;
            }
            sourceMark.position=SourcePoint;
            sourceMark.gameObject.SetActive(true);
            obscuring.gameObject.SetActive(true);
            Bleeding=Obscured=true;
            ActiveTool=gauze=NewPart(6,FieldTray+Vector3.up*.04f,new Vector3(.063f,.029f,.052f));
            gauze.transform.Find("Model").localScale=Vector3.one*.48f;
            Prop(gauze.transform,"ContactPad",DressingTip,new Vector3(.038f,.03f,.035f),Color.white);
            gauze.gameObject.SetActive(true);
        }

        void StartAssessment()
        {
            guide.gameObject.SetActive(false);
            guard.gameObject.SetActive(false);
            if(!Case.rinse || irrigator) return;
            var go=new GameObject("示教冲洗器");
            go.SetActive(false);
            go.transform.SetParent(fieldStand,false);
            go.transform.position=FieldTray+Vector3.up*.05f;
            Prop(go.transform,"Bottle",go.transform.position,new Vector3(.044f,.042f,.044f),Blue,PrimitiveType.Cylinder);
            Prop(go.transform,"Outlet",go.transform.position-Vector3.up*.057f,new Vector3(.014f,.017f,.014f),Color.white,PrimitiveType.Cylinder);
            rinseStream=Prop(go.transform,"Stream",go.transform.position-Vector3.up*.084f,new Vector3(.006f,.01f,.006f),Mint,PrimitiveType.Cylinder);
            rinseStream.gameObject.SetActive(false);
            ActiveTool=irrigator=PreparationBench.Grab(go,new Vector3(.045f,.084f,.045f));
            go.transform.rotation=Quaternion.Euler(0,0,90);
            go.SetActive(true);
        }

        void UpdateAssessment()
        {
            if(CurrentStage==Stage.S38)
            {
                if(!Case.rinse || rinsed || !initialCheck) return;
                if(!irrigator) { StartAssessment(); ShowExcision(); return; }
                var hand=Holding(irrigator);
                bool valid=hand && hand.GetSqueezeAxis()>.6f && Vector3.Distance(DressingTip,AssessmentPoint)<.032f
                    && Vector3.Dot(irrigator.transform.up,patch.up)>.35f;
                rinseStream.gameObject.SetActive(valid);
                if(!valid) { holdContact=0; return; }
                holdContact+=Time.deltaTime;
                if(holdContact<.32f || !intake.Record("S38","虚拟冲洗器对准并触发，等待复查")) return;
                rinsed=true;
                rinseStream.gameObject.SetActive(false);
                ShowExcision();
                return;
            }
            var holder=Holding(gauze);
            if(!holder || (!Bleeding && !Obscured)) { holdContact=0; return; }
            bool clearing=Obscured && Vector3.Distance(DressingTip,ClearPoint)<.023f;
            bool source=Bleeding && Vector3.Distance(DressingTip,SourcePoint)<.023f;
            if((!source && !clearing) || Vector3.Dot(gauze.transform.up,patch.up)<.32f)
            { holdContact=0; return; }
            holdContact+=Time.deltaTime;
            if(holdContact<.16f) return;
            holdContact=0;
            if(source && Case.persistentBleeding)
            { BlockOperation("X08 持续出血，停止示教并求助",false,true); return; }
            if(!intake.Record(StepId,gauze.name+(source?" 处理示教点 "+(Contacts+1):" 已清除遮挡"),"检查")) return;
            if(source)
            {
                Contacts++;
                Bleeding=Contacts<Sources;
                sourceMark.position=SourcePoint;
                sourceMark.gameObject.SetActive(Bleeding);
            }
            else
            {
                Obscured=false;
                obscuring.gameObject.SetActive(false);
            }
            PulseHaptic(holder.left);
            ShowExcision();
        }

        void ChooseAssessment()
        {
            if(Bleeding || Obscured || Case.persistentBleeding)
            {
                if(Case.persistentBleeding) { BlockOperation("X08 持续出血，需指导医师接手",false,true); return; }
                if(intake.Record(StepId,"X08 仍有出血点或视野遮挡","错误"))
                    intake.Notice(Bleeding?"仍有未处理的出血点。":"尚未清除视野遮挡。",true);
                return;
            }
            if(CurrentStage!=Stage.S38)
            {
                if(!FinishStep("已复查全部标记及视野，护士收回纱布 "+gauze.name)) return;
                gauze.gameObject.SetActive(false);
                ActiveTool=null;
                SetExcisionStep(CurrentStage==Stage.S29?Stage.S30:Stage.S38);
                return;
            }
            if(Case.residual || !SentForReview) { intake.Notice("仍有未复核项目。",true); return; }
            if(!initialCheck)
            {
                if(!intake.Record("S38","检查创腔与用品去向，标本已交接，视野清楚","检查")) return;
                initialCheck=true;
                StartAssessment();
                ShowExcision();
                return;
            }
            if(Case.rinse && !rinsed) { intake.Notice("已启用虚拟冲洗，请完成后再复查。",true); return; }
            if(!FinishStep("创腔评估已确认，"+(Case.rinse?"教学冲洗及复查已完成":"冲洗不适用")+"，等待关闭前清点")) return;
            if(irrigator) irrigator.gameObject.SetActive(false);
            ActiveTool=null;
            cavityChecked=true;
            ShowExcision();
        }

        void ShowAssessment()
        {
            if(CurrentStage==Stage.S38)
            {
                MarkContact(Case.rinse && initialCheck && !rinsed);
                if(cavityChecked)
                    intake.Content("关闭前准备已完成","护士    「下一步 S39 关闭前清点。」\n请到器械台逐件核对编号和去向。","空手换位。","继续 S39","返回大厅复盘");
                else
                    intake.Content("创腔评估",!initialCheck?"复核创腔、视野和材料去向。\n标本已交接，纱布已收回。":
                        Case.rinse?(rinsed?"请交回冲洗器，重新检查创腔。":"使用蓝色示教冲洗器，对准标记后扣扳机。"):"本例冲洗不适用，请确认检查结果。",
                        "模拟训练，不使用皮肤消毒用品。",initialCheck?"确认评估":"检查创腔");
                return;
            }
            MarkContact(Bleeding || Obscured);
            intake.Content(CurrentStage==Stage.S29?"早期止血示教":"再次检查与止血",
                "用纱布白色接触面处理红点和暗色遮挡。\n已处理    "+Contacts+" / "+Sources+"        视野    "+(Obscured?"有遮挡":"已清晰")+
                "\n编号    "+gauze.name,"两项分别确认，完成后请将纱布交回床旁台。","复查并交回");
        }
    }
}
