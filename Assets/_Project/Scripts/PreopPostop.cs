using System;
using UnityEngine;

namespace ShuQi.VR
{
    [Serializable]
    public sealed class PostopScenario
    {
        [Tooltip("进入 S50、S57 或 S58 前开启，纠正后需重新核对当前页。")]
        public bool countConflict,specimenConflict;
        public bool distressAtRecovery,distressAtTeachBack,distressAtExit;
        [Tooltip("求助后仍未解决，关闭再求助可继续复查。")]
        public bool unresolved;
        [Tooltip("S56 模拟患者漏讲警示征象，需补讲再复述。")]
        public bool missingTeachBack;
    }

    public sealed partial class PreopCheck
    {
        bool InPost=>CurrentStage>=Stage.S48 && CurrentStage<=Stage.S58;
        PostopScenario Post=>intake.postop;
        Transform hygieneStand=>intake.hygieneStand;
        string postStop;
        bool helpReceived,signOutDone,chartDone,exitDone;
        int signRow,chartRows;
        bool CheckingRecords=>CurrentStage==Stage.S50 || CurrentStage==Stage.S57 || CurrentStage==Stage.S58;
        bool Distress=>CurrentStage==Stage.S53 && CanAskPatient && Post.distressAtRecovery ||
            CurrentStage==Stage.S56 && Post.distressAtTeachBack || CurrentStage==Stage.S58 && Post.distressAtExit;

        void GoPost(Stage next,Transform stand,Action arrived=null)
        {
            if(!stand || Post==null) { intake.Notice("请检查术后站位和情景配置。",true); return; }
            Travel(next,arrived,false,stand);
        }

        void UpdatePost()
        {
            if(CurrentStage<=Stage.S52 && CurrentStage!=Stage.S50) { UpdateAftercare(); return; }
            if(intake.Busy || movingPrep || postStop!=null) return;
            if(CurrentStage==Stage.S53) UpdateRecovery();
            if(Distress || (CheckingRecords && (Post.countConflict || Post.specimenConflict))) CheckPostStop();
        }

        bool Saved(string step,string value="")=>intake.Preview ||
            (step=="S05" || step=="S36" || step=="S47" ? intake.Session.BeforePractice : intake.Session.Record)
                .events.Exists(e=>e.step==step && e.kind=="完成" && e.message.Contains(value));

        // S52 会脱套，S53 会撤支撑。只复查已经交接的实物和记录，不再套用术前姿态约束。
        string PostProblem()
        {
            if(Distress) return "X13 患者反馈明显不适";
            if(!CheckingRecords) return null;
            if(Post.specimenConflict || !SentForReview || !MatchesSpecimen || !Saved("S36",SpecimenId) ||
               (!intake.Preview && SpecimenId!="SP-"+intake.Session.Record.SpecimenOwner)) return "X09 标本或送检记录不一致";
            if(Post.countConflict || !finalCounted || CountBlocked || string.IsNullOrEmpty(finalSnapshot) ||
               !Saved("S47",finalSnapshot) || AuditProblem()!=null) return "X10 清点编号或去向不符";
            if(!DressingConfirmed || !dressing || !dressing.gameObject.activeInHierarchy ||
               !Saved("S49",DressingName) || !Saved("S05",intake.plannedProcedure)) return "X12 术式或敷料记录不全";
            if(CurrentStage!=Stage.S50 && (!signOutDone || !SortedTools || !HandsClean || !RecoveryConfirmed ||
               !Saved("S50") || !Saved("S51") || !Saved("S52") || !Saved("S53") || !Saved("S54") ||
               !Saved("S55") || !Saved("S56"))) return "X12 交接、观察或宣教记录不全";
            if(CurrentStage==Stage.S58 && (!chartDone || !Saved("S57",SpecimenId))) return "X12 病历未提交";
            return null;
        }

        bool CheckPostStop()
        {
            string problem=PostProblem();
            if(problem==null) return false;
            if(intake.Record(StepId,problem+"，暂停推进","异常"))
            {
                postStop=problem;
                helpReceived=false;
                ShowPost();
            }
            return true;
        }

        void HandlePostStop(int option)
        {
            if(option==1)
            {
                if(intake.Record(StepId,postStop+"，本次未完成","中止")) intake.rig.ReturnToHall();
                return;
            }
            if(!helpReceived)
            {
                if(!intake.Record(StepId,postStop+"，呼叫指导人员","求助")) return;
                intake.Nurse();
                helpReceived=true;
                ShowPost();
                return;
            }
            if(Post.unresolved)
            {
                intake.Notice("指导人员尚未确认解决，保持暂停。",true);
                return;
            }
            // 清除当前模拟项，不允许覆盖真实记录差异或其他未处理异常。
            if(postStop.StartsWith("X09")) Post.specimenConflict=false;
            if(postStop.StartsWith("X10")) Post.countConflict=false;
            if(postStop.StartsWith("X13"))
            {
                if(CurrentStage==Stage.S53) Post.distressAtRecovery=false;
                if(CurrentStage==Stage.S56) Post.distressAtTeachBack=false;
                if(CurrentStage==Stage.S58) Post.distressAtExit=false;
            }
            if(PostProblem()==postStop) { intake.Notice("资料仍有出入，不能继续。",true); return; }
            if(!intake.Record(StepId,postStop+"，指导人员已复核，重新确认当前环节","纠正")) return;
            postStop=null;
            if(CurrentStage==Stage.S50) signRow=0;
            if(CurrentStage==Stage.S53) ResetObservation();
            if(CurrentStage==Stage.S56) lesson=0;
            if(CurrentStage==Stage.S57) chartRows=0;
            if(!CheckPostStop()) ShowPost();
        }

        void ChoosePost(int option)
        {
            if(intake.Busy || movingPrep || HandsHoldingAnything()) return;
            if(postStop!=null) { HandlePostStop(option); return; }
            if(CheckPostStop()) return;
            switch(CurrentStage)
            {
                case Stage.S50: ChooseSignOut(option); break;
                case Stage.S53: ChooseRecovery(option); break;
                case Stage.S54: case Stage.S55: case Stage.S56: ChooseCounsel(option); break;
                case Stage.S57: ChooseChart(option); break;
                case Stage.S58: LeaveRoom(); break;
                default: ChooseAftercare(option); break;
            }
        }

        void ShowPost()
        {
            bool care=CurrentStage<=Stage.S52,exit=CurrentStage>=Stage.S57;
            string title=StepId+(care?"    术后处理":exit?"    记录与离室":"    观察与宣教");
            intake.Layout(title,CurrentStage-(care?Stage.S48:exit?Stage.S57:Stage.S53),care?5:exit?2:4,true);
            if(postStop!=null)
                intake.Content("暂停当前环节",postStop+"\n"+(helpReceived?"指导人员已到场，请确认复核结果。":"请呼叫指导人员，暂缓后续操作。"),
                    "未解决时不能离室或结算。",helpReceived?"复核处理结果":"呼叫指导","中止并复盘");
            else if(CurrentStage==Stage.S50)
            {
                if(signRow<5) intake.Content("第三次团队核查    "+(signRow+1)+" / 5","护士    「请读回本项。」\n"+SignLine,
                    "核对本轮记录后逐项确认。","读回并核对","跳过本项");
                else intake.Content("结束核查    Sign Out","护士    「五项均已读回，准备分类交接。」","请空手前往器械台。","共同确认并交接");
            }
            else if(CurrentStage==Stage.S53) ShowRecovery();
            else if(CurrentStage<=Stage.S52) ShowAftercare();
            else if(CurrentStage<=Stage.S56) ShowCounsel();
            else if(CurrentStage==Stage.S57)
                intake.Content("本轮手术记录",ChartLine(0)+"\n"+ChartLine(1)+"\n"+ChartLine(2),
                    "逐项核对后提交给接班人员。",ChartButton(0,"术式"),ChartButton(1,"送检"),ChartButton(2,"交代"),"提交记录");
            else intake.Content("离室交接",intake.patientName+"    "+intake.plannedSite+"    "+Stamp+
                    "\n已确认观察及宣教，标本待回报。\n护士    「记录已接收，请核对复诊安排。」",
                    intake.Preview?"预览不进入正式复诊。":"保存后跳转至模拟复诊日。",intake.Preview?"返回大厅":"确认交接并复诊");
            SyncBoard(title,intake.heading.text,intake.note.text);
        }

        string SignLine=>signRow==0?intake.patientName+"    "+intake.plannedSite+"    "+intake.plannedProcedure:
            signRow==1?"最终清点 "+(audit.Count-1)+" 件，缝针回收 "+ReturnedCount+" / "+NeedleCount:
            signRow==2?"标本 "+Stamp+" 已送检，病理待回报":
            signRow==3?"刀具已停放，隔离回收 "+audit.FindAll(x=>x.place==Isolated).Count+" 件，核对器械去向":
            DressingName+"，观察后交代复诊安排";

        void ChooseSignOut(int option)
        {
            if(signRow<5)
            {
                if(option!=0) { Missing("团队核查须逐项读回。"); return; }
                if(!intake.Record("S50","护士确认 "+SignLine,"读回")) return;
                signRow++;
                intake.Nurse();
                ShowPost();
                return;
            }
            if(!signOutDone && !FinishStep("结束核查（Sign Out）五项一致 "+SpecimenId)) return;
            signOutDone=true;
            GoPost(Stage.S51,countBench.stand,StartAftercare);
        }

        void Missing(string why)
        {
            if(intake.Record(StepId,"X12 "+why,"错误")) intake.Notice(why,true);
        }

        string ChartButton(int index,string text)=>((chartRows&(1<<index))==0?"核对":"已核")+text;
        string ChartLine(int index)=>index==0?intake.plannedSite+" "+intake.plannedProcedure+" "+MaterialCode+" 表层"+SkinDone+"针":
            index==1?"已清点，回收针 "+ReturnedCount+" 枚，送检 "+Stamp:
            DressingName+"，观察与宣教已确认";

        void ChooseChart(int option)
        {
            if(option<3)
            {
                if((chartRows&(1<<option))!=0 || !intake.Record("S57",ChartLine(option),"核对")) return;
                chartRows|=1<<option;
                ShowPost();
                return;
            }
            if(chartRows!=7) { Missing("手术记录还有未核对项。"); return; }
            if(!chartDone && !FinishStep("提交 "+intake.patientName+" "+ChartLine(0)+" "+Route+" "+ChartLine(1)+" "+SpecimenId+" "+ChartLine(2))) return;
            chartDone=true;
            GoPost(Stage.S58,intake.exitStand);
        }

        void LeaveRoom()
        {
            if(intake.Preview) { intake.rig.ReturnToHall(); return; }
            if(!exitDone && !FinishStep("已完成离室交接，预约复诊核对 "+SpecimenId)) return;
            exitDone=true;
            var session=intake.Session;
            session.Visit=new FollowupData { patient=intake.patientName,site=intake.plannedSite,specimenId=SpecimenId,
                dressing=DressingName,thread=MaterialCode,skinCount=SkinDone,deep=deepRequired };
            if(!session.LoadFollowup()) intake.Notice(session.LoadingError,true);
        }
    }
}
