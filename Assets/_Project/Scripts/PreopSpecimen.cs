using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        Transform specimenJar,specimenLid,specimenLabel;
        string packedId,formId,caseName,caseBirth,caseSite;
        bool labelConflict;
        int readBack;
        public bool SentForReview { get; private set; }
        public bool SpecimenMismatch=>labelConflict;
        string Stamp=>SpecimenId.Substring(0,11);
        string LabelId=>Case.wrongSpecimenLabel?"SP-错签":packedId;
        bool MatchesSpecimen=>Specimen && Specimen.parent==specimenJar && Specimen.name==SpecimenId &&
            specimenJar.gameObject.activeInHierarchy && specimenLabel.gameObject.activeInHierarchy &&
            specimenLid.gameObject.activeInHierarchy && LabelId==SpecimenId && formId==SpecimenId &&
            caseName==intake.patientName && caseBirth==intake.birthDate && caseSite==intake.plannedSite;

        void PackSpecimen()
        {
            packedId=formId=SpecimenId;
            caseName=intake.patientName;
            caseBirth=intake.birthDate;
            caseSite=intake.plannedSite;
            inDish=false;
            Specimen.SetParent(specimenJar,true);
            Specimen.position=specimenJar.position;
            specimenLid.gameObject.SetActive(true);
            specimenLabel.gameObject.SetActive(true);
            prepBench.Label(specimenLabel,Stamp,.115f,new Vector3(0,0,-.003f),0).fontSize=36;
        }

        void UpdateLabelCheck()
        {
            if(labelConflict || MatchesSpecimen) return;
            if(!intake.Record("S36","X09 容器 "+LabelId+" 与申请单 "+formId+" 或交接信息不符","异常")) return;
            labelConflict=true;
            readBack=0;
            ShowSpecimen();
        }

        void ChooseSpecimen(int option)
        {
            if(labelConflict)
            {
                if(!intake.Record("S36","与护士复核原始标本，原标签 "+LabelId+"，核回 "+SpecimenId,"纠正")) return;
                Case.wrongSpecimenLabel=false;
                if(!MatchesSpecimen) { intake.Notice("包装或编号仍有疑点，禁止登记。",true); return; }
                labelConflict=false;
                intake.Nurse();
                ShowSpecimen();
                return;
            }
            if(!MatchesSpecimen) { UpdateLabelCheck(); return; }
            if(option==1) { intake.Notice("护士    「请再次查看两栏，不符时暂停送检。」"); return; }
            if(readBack<4)
            {
                if(!intake.Record("S36",CheckLabelTitle()+" "+SpecimenId,"读回")) return;
                readBack++;
                intake.Nurse();
                ShowSpecimen();
                return;
            }
            if(!FinishStep("护士封装并登记送检 "+SpecimenId+"，病理待回报")) return;
            SentForReview=true;
            SetExcisionStep(Stage.S37);
        }

        string CheckLabelTitle()=>readBack==0?"身份":readBack==1?"部位":readBack==2?"标本名称":"送检单";

        void ShowSpecimen()
        {
            if(labelConflict)
            {
                intake.Content("X09    暂停送检","容器    "+(Case.wrongSpecimenLabel?LabelId:Stamp)+"\n申请单    "+Stamp+"\n请护士核对原始标本与容器。","纠正后须从头读回。","护士复核标签");
                return;
            }
            if(readBack==4)
            {
                intake.Content("四项读回完成","护士    「容器已封装，申请单与标本一致。」\n编号    "+Stamp+"\n病理结果待回报。","无需触碰容器外侧。","确认送检");
                return;
            }
            string value=readBack==0?caseName+" "+caseBirth:readBack==1?caseSite:readBack==2?"上背部浅表肿物":Stamp;
            string source=readBack==0?intake.patientName+" "+intake.birthDate:readBack==1?intake.plannedSite:readBack==2?"上背部浅表肿物":formId.Substring(0,11);
            intake.Content("护士封装    "+CheckLabelTitle()+"    "+(readBack+1)+" / 4",
                "容器标签    "+value+"\n申请记录    "+source+"\n标本编号    "+Stamp,
                "逐项核对并向护士读回。","读回"+CheckLabelTitle(),"再次查看");
        }
    }
}
