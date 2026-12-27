namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        int lesson;
        const string CareAdvice="按院方交代保护敷料，保持清洁。";
        const string FollowAdvice="按预约复诊并核对病理，是否拆线由复诊团队评估。";
        const string WarningAdvice="红肿扩大、疼痛加重或出现异常渗液时，及时联系医疗团队。";

        void ChooseCounsel(int option)
        {
            if(CurrentStage==Stage.S54)
            {
                if(lesson==0)
                {
                    if(!intake.Record(StepId,MaterialCode+" "+DressingName+" "+CareAdvice,"讲解")) return;
                    lesson=1;
                }
                else
                {
                    if(option!=0) { Missing("请回答患者的护理疑问。"); return; }
                    if(!FinishStep("已说明本例敷料护理，敷料松脱时联系院方")) return;
                    CurrentStage=Stage.S55;
                    lesson=0;
                }
            }
            else if(CurrentStage==Stage.S55)
            {
                if(lesson==0)
                {
                    if(!intake.Record(StepId,FollowAdvice,"讲解")) return;
                    lesson=1;
                }
                else
                {
                    if(option!=1) { Missing("本轮仅已送检，请交代如何获取结果。"); return; }
                    if(!FinishStep("已说明复诊与拆线评估，病理待回报，按院方渠道核对 "+SpecimenId)) return;
                    CurrentStage=Stage.S56;
                    lesson=0;
                }
            }
            else if(lesson==0)
            {
                if(!intake.Record(StepId,WarningAdvice,"讲解")) return;
                lesson=1;
            }
            else if(lesson==1)
            {
                if(option==0) { Missing("仅回答「知道了」不能代替复述。"); return; }
                if(!intake.Record(StepId,Post.missingTeachBack?"X12 患者漏述异常征象与求助":"患者已复述护理、复诊和异常求助","复述")) return;
                lesson=Post.missingTeachBack?2:3;
            }
            else if(lesson==2)
            {
                if(option!=0) { Missing("患者漏述异常求助，请先补讲。"); return; }
                if(!intake.Record(StepId,"X12 仅补讲异常求助 "+WarningAdvice,"纠正")) return;
                Post.missingTeachBack=false;
                lesson=1;
            }
            else
            {
                if(!counselDone && !FinishStep("已确认患者复述护理、复诊及异常求助")) return;
                counselDone=true;
                GoPost(Stage.S57,intake.chartStand);
                return;
            }
            ShowPost();
        }

        bool counselDone;

        void ShowCounsel()
        {
            if(CurrentStage==Stage.S54)
            {
                if(lesson==0) intake.Content("伤口与敷料护理",MaterialCode+"    "+DressingName+"\n"+CareAdvice,Unreviewed,"讲解护理");
                else intake.Content("患者提问","「如果敷料松了，该怎么办？」","选择合适的回应。","联系院方确认","略过问题");
            }
            else if(CurrentStage==Stage.S55)
            {
                if(lesson==0) intake.Content("复诊和拆线评估",FollowAdvice+"\n标本 "+Stamp+"    病理待回报",Unreviewed,"说明复诊安排");
                else intake.Content("患者提问","「病理结果现在就能确定吗？」","按本次送检记录作答。","现在就确定","待回报后向院方核对");
            }
            else if(lesson==0) intake.Content("说明异常征象",WarningAdvice,Unreviewed,"讲解异常求助");
            else if(lesson==1) intake.Content("确认患者理解","患者    「我知道了。」","请患者用自己的话说一遍。","知道了即可","邀请复述");
            else if(lesson==2) intake.Content("复述缺项","「保护敷料，按预约复诊并核对报告。」\n还没有说到哪些变化需要求助。","只补讲遗漏的内容，再请患者复述。","补讲异常求助","直接通过");
            else intake.Content("核对复述","「我会保护敷料，按约复诊，核对报告。\n红肿扩大、疼痛加重或有异常渗液，\n我会及时联系医疗团队。」","确认后前往病历位。","确认复述");
        }
    }
}
