using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShuQi.VR
{
    // S08 说明手术并确认知情同意（作为 PreopCheck 的分部实现，共享同一场景组件与面板）。
    // 教学占位文案均标待医学审核。
    public sealed partial class PreopCheck
    {
        public enum ConsentPage { Menu, Explain, Form, FormStop, Willingness, Refused, Finished }
        public ConsentPage CurrentConsent { get; private set; }
        public bool ConsentCompleted { get; private set; }
        public bool ConsentRefused { get; private set; }

        [Header("S08 说明手术与知情同意（模拟记录与意愿开关，待医学审核）")]
        public string consentPatientName="林安";
        public string consentProcedure="浅表脂肪瘤切除术";
        public string consentSite="上背部";
        public bool consentRiskListed=true;
        public bool consentSigned=true;
        [Tooltip("勾选后模拟患者听取说明后表达顾虑并拒绝继续手术，用于验证安全中止分支")]
        public bool patientRefuses;

        // 三项独立核实状态：说明与答疑、模拟同意记录内容+签字、患者理解与当前意愿
        [NonSerialized] public bool consentExplained, consentContentChecked, consentRecordVerified, consentWillingnessConfirmed;
        string consentStopReason;

        const string ConsentStep="S08";

        string ConsentConflict
        {
            get
            {
                if(consentPatientName!=intake.patientName) return "同意记录患者姓名不符（记录 "+consentPatientName+" / 病历 "+intake.patientName+"）";
                if(consentProcedure!=intake.plannedProcedure) return "同意记录拟行术式不符（记录 "+consentProcedure+" / 病历 "+intake.plannedProcedure+"）";
                if(consentSite!=intake.plannedSite) return "同意记录手术部位不符（记录 "+consentSite+" / 病历 "+intake.plannedSite+"）";
                if(!consentRiskListed) return "同意记录缺少局麻方式或常见风险记载";
                if(!consentSigned) return "模拟同意记录尚未完成患者签字";
                return null;
            }
        }

        void SyncConsent()
        {
            if(ConsentConflict!=null) { consentContentChecked=false; consentRecordVerified=false; }
            if(patientRefuses) consentWillingnessConfirmed=false;
        }

        int ConsentResolvedCount => (consentExplained?1:0)+(consentRecordVerified?1:0)+(consentWillingnessConfirmed?1:0);

        public bool BeginConsent()
        {
            if(!Completed || CurrentStage==Stage.S08) return false;
            consentExplained=consentContentChecked=consentRecordVerified=consentWillingnessConfirmed=false;
            ConsentCompleted=ConsentRefused=false;
            consentStopReason=null;
            intake.EnsureActions(4);
            if(!intake.Record(ConsentStep,"开始说明手术并核对知情同意","流程")) return false;
            CurrentStage=Stage.S08;
            ShowConsent(ConsentPage.Menu);
            return true;
        }

        void ChooseConsent(int option)
        {
            SyncConsent();
            switch(CurrentConsent)
            {
                case ConsentPage.Menu:
                    if(option==0)
                    {
                        if(!intake.Record(ConsentStep,consentExplained?"复查手术说明与患者答疑":"查看手术说明要点并准备答疑")) return;
                        ShowConsent(ConsentPage.Explain);
                    }
                    else if(option==1)
                    {
                        if(!intake.Record(ConsentStep,consentRecordVerified?"复查模拟知情同意记录":"翻查模拟知情同意记录")) return;
                        ShowConsent(ConsentPage.Form);
                    }
                    else if(option==2)
                    {
                        if(!consentExplained)
                        {
                            if(intake.Record(ConsentStep,"尚未完成手术说明与答疑即尝试确认意愿","提示"))
                                intake.Notice("信息不足    请先完成「说明：过程答疑」，在患者充分知情后再确认手术意愿。",true);
                            return;
                        }
                        if(!intake.Record(ConsentStep,"询问患者理解程度与当前手术意愿")) return;
                        ShowConsent(ConsentPage.Willingness);
                    }
                    else
                    {
                        var missing=new List<string>();
                        if(!consentExplained) missing.Add("手术说明与患者答疑");
                        if(!consentRecordVerified) missing.Add("模拟同意记录内容核对");
                        if(!consentWillingnessConfirmed) missing.Add("患者理解与当前意愿确认");
                        if(missing.Count>0)
                        {
                            if(intake.Record(ConsentStep,"漏项：尚未完成 "+string.Join("、",missing),"提示"))
                                intake.Notice("漏项    尚未完成："+string.Join("、",missing)+"。三项均核实后才能继续。",true);
                            return;
                        }
                        if(!intake.Record(ConsentStep,"手术说明、模拟同意记录与患者意愿均已核实","完成")) return;
                        ConsentCompleted=true;
                        intake.Nurse();
                        ShowConsent(ConsentPage.Finished);
                    }
                    break;

                case ConsentPage.Explain:
                    if(option==0)
                    {
                        if(!consentExplained && !intake.Record(ConsentStep,"已说明局麻、切除过程与术后风险并回应患者提问")) return;
                        consentExplained=true;
                        ShowConsent(ConsentPage.Menu);
                        intake.Notice("患者    「明白了，打局麻时清醒但不疼，术后会留小切口痕迹并按要求护创，我都清楚了。」");
                    }
                    else if(option==1)
                    {
                        if(intake.Record(ConsentStep,"未解答患者疑问，仅催促签字","错误"))
                            intake.Notice("信息不足    尚未回应患者对局麻状态与术后切口的疑问，不能跳过说明。",true);
                    }
                    else ShowConsent(ConsentPage.Menu);
                    break;

                case ConsentPage.Form:
                    if(!consentContentChecked)
                    {
                        if(option==0)
                        {
                            string conflict=ConsentConflict;
                            if(conflict!=null) { BlockConsentForm(conflict); return; }
                            if(!intake.Record(ConsentStep,"已逐项核对同意记录姓名、术式、部位与风险条款")) return;
                            consentContentChecked=true;
                            ShowConsent(ConsentPage.Form);
                        }
                        else if(option==1)
                        {
                            if(intake.Record(ConsentStep,"仅选择已签字而未核对同意记录具体内容","错误"))
                                intake.Notice("仅看「已签字」不能通过！必须先逐项核对姓名、拟行术式、部位与风险条款。",true);
                        }
                        else if(option==2)
                        {
                            string conflict=ConsentConflict;
                            if(conflict!=null) { BlockConsentForm(conflict); return; }
                            if(intake.Record(ConsentStep,"请求护士协助复查模拟同意记录","求助"))
                            {
                                intake.Nurse();
                                intake.Notice("护士    「已协助复查，同意记录各条款与病历一致，请继续完成核对。」");
                            }
                        }
                        else ShowConsent(ConsentPage.Menu);
                    }
                    else
                    {
                        if(option==0)
                        {
                            string conflict=ConsentConflict;
                            if(conflict!=null) { BlockConsentForm(conflict); return; }
                            if(!consentRecordVerified && !intake.Record(ConsentStep,"模拟知情同意记录条款与签字均已核实")) return;
                            consentRecordVerified=true;
                            ShowConsent(ConsentPage.Menu);
                        }
                        else ShowConsent(ConsentPage.Menu);
                    }
                    break;

                case ConsentPage.FormStop:
                    if(!intake.Record(ConsentStep,"X01 团队已复核并补正模拟同意记录，重新逐项核对条款","纠正")) return;
                    consentPatientName=intake.patientName;
                    consentProcedure=intake.plannedProcedure;
                    consentSite=intake.plannedSite;
                    consentRiskListed=true;
                    consentSigned=true;
                    consentContentChecked=consentRecordVerified=false;
                    consentStopReason=null;
                    intake.Nurse();
                    ShowConsent(ConsentPage.Form);
                    intake.Notice("护士    「已按模拟病例补正同意记录，请重新逐项核对条款与签字。」");
                    break;

                case ConsentPage.Willingness:
                    if(patientRefuses)
                    {
                        if(option==0)
                        {
                            if(!intake.Record(ConsentStep,"患者表达顾虑并拒绝继续手术（希望与家人商量），已按规范停止推进","中止")) return;
                            ConsentRefused=true;
                            consentWillingnessConfirmed=false;
                            intake.Nurse();
                            ShowConsent(ConsentPage.Refused);
                        }
                        else
                        {
                            if(intake.Record(ConsentStep,"患者明确拒绝后仍试图凭签字继续推进","错误"))
                                intake.Notice("患者有权随时撤回同意！患者拒绝时严禁继续推进，必须选择停止本轮手术。",true);
                        }
                    }
                    else
                    {
                        if(option==0)
                        {
                            if(!consentWillingnessConfirmed && !intake.Record(ConsentStep,"患者已确认理解手术说明并自愿同意继续")) return;
                            consentWillingnessConfirmed=true;
                            ShowConsent(ConsentPage.Menu);
                        }
                        else ShowConsent(ConsentPage.Menu);
                    }
                    break;

                case ConsentPage.Refused:
                    intake.rig.ReturnToHall();
                    break;

                case ConsentPage.Finished:
                    if(option==1) { intake.rig.ReturnToHall(); return; }
                    BeginSiteMark();
                    break;
            }
        }

        void BlockConsentForm(string reason)
        {
            consentStopReason=reason;
            consentContentChecked=consentRecordVerified=false;
            if(intake.Record(ConsentStep,"X01 "+reason,"异常")) ShowConsent(ConsentPage.FormStop);
        }

        string ConsentStatus()
        {
            string s1=(consentExplained?"已核实          ":"未完成          ")+"说明局麻、切除过程与术后风险并回应提问";
            string s2=(consentRecordVerified?"已核实          ":consentContentChecked?"待确认签字      ":"未核对          ")+"翻查模拟知情同意记录（条款与签字）";
            string s3=(ConsentRefused?"已拒绝(停止)    ":consentWillingnessConfirmed?"已核实          ":"未确认          ")+"确认患者理解程度与当前手术意愿";
            return s1+"\n"+s2+"\n"+s3;
        }

        void ShowConsent(ConsentPage page)
        {
            SyncConsent();
            CurrentConsent=page;
            int resolved=ConsentResolvedCount;
            int index=page==ConsentPage.Finished?3:Mathf.Min(resolved,2);
            intake.Layout("S08  说明手术与知情同意",index,4,true);
            SyncBoard("S08 说明手术与知情同意",
                "说明答疑 "+(consentExplained?"已核实":"待完成")+"  ·  同意记录 "+(consentRecordVerified?"已核实":"待核对")+"  ·  患者意愿 "+(ConsentRefused?"已拒绝":consentWillingnessConfirmed?"已确认":"待确认"),
                page==ConsentPage.Refused?"患者拒绝继续  ·  本轮已安全停止":page==ConsentPage.Finished?"S08 已核实  ·  下一步 S09 部位标记":"仅看签字不通过  ·  三项齐全后继续");

            switch(page)
            {
                case ConsentPage.Menu:
                {
                    string hint=Guided?"依次完成手术说明答疑、同意记录核对与患者意愿确认；拒绝时须立即停止。":"请分别核实手术说明、模拟同意记录与患者意愿。";
                    intake.Content(resolved==3?"知情同意三项核实已齐全":"说明手术并确认知情同意",
                        ConsentStatus(),hint,
                        consentExplained?"已说明：过程":"说明：过程答疑",
                        consentRecordVerified?"已核实：记录":"核对：同意记录",
                        consentWillingnessConfirmed?"已确认：意愿":"询问：患者意愿",
                        "完成同意确认");
                    int focus=!consentExplained?0:!consentRecordVerified?1:!consentWillingnessConfirmed?2:3;
                    intake.Highlight(focus);
                    break;
                }
                case ConsentPage.Explain:
                    intake.Content("说明手术目的、过程与风险",
                        "说明要点    清醒局部麻醉、切除上背部浅表肿物送检、术后护创与出血感染风险\n患者提问    「打局部麻药时我还是清醒的吗？术后背上会留切口痕迹吗？」",
                        (Guided?"如实回应患者对局麻感受与切口护理的疑问，不得敷衍催签。":"请选择回应患者提问的方式。")+Unreviewed,
                        "说明清醒局麻与伤口","催促直接签字不解释","返回同意清单");
                    break;

                case ConsentPage.Form:
                {
                    string body="患者姓名    "+consentPatientName+"        拟行术式    "+consentProcedure+
                        "\n手术部位    "+consentSite+"        风险与护创条款    "+(consentRiskListed?"已列明":"缺失")+
                        "\n模拟签字    "+(consentSigned?(consentContentChecked?"患者已签字（条款已核对）":"患者已签字（待核对条款）"):"未签字");
                    if(!consentContentChecked)
                    {
                        intake.Content("翻查模拟知情同意记录",body,
                            (Guided?"先逐项核对姓名、术式、部位与风险条款；仅看「已签字」不能通过。":"请核对模拟同意记录内容与签字。")+Unreviewed,
                            "核对记录条款","仅看已签字通过","有差异，暂停","返回同意清单");
                    }
                    else
                    {
                        intake.Content("确认模拟知情同意记录有效",body,
                            "姓名、术式、部位与风险条款已核对一致，请结合签字确认记录有效。"+Unreviewed,
                            "确认同意记录有效","返回同意清单");
                    }
                    break;
                }
                case ConsentPage.FormStop:
                    intake.Content("暂停核对    /    同意记录异常",
                        "发现问题    "+consentStopReason+"\n病历计划    "+intake.patientName+"  /  "+intake.plannedSite+"  /  "+intake.plannedProcedure+"\n已暂停推进，请交由虚拟团队核实补正。",
                        "X01    不得仅凭签字放行或自行涂改同意记录。","请求团队复核记录");
                    intake.Notice("X01    不得仅凭签字放行或自行涂改同意记录。",true);
                    break;

                case ConsentPage.Willingness:
                    if(patientRefuses)
                    {
                        intake.Content("患者表达顾虑并拒绝继续",
                            "询问    「刚才说明的局麻方式、风险和术后护创都清楚了吗？现在同意手术吗？」\n患者    「听完以后我还是有顾虑，今天不想做了，想先回去和家人商量。」",
                            "患者明确拒绝或撤回意愿时，必须立即停止推进，不得凭已签字继续！"+Unreviewed,
                            "尊重意愿，停止手术","仍按已签字继续手术");
                        intake.Notice("患者明确拒绝或撤回意愿时，必须立即停止推进，不得凭已签字继续！"+Unreviewed,true);
                    }
                    else
                    {
                        intake.Content("确认患者理解程度与当前意愿",
                            "询问    「刚才说明的局麻方式、风险和术后护创都清楚了吗？现在同意手术吗？」\n患者    「都听明白了，同意记录我也确认过，我同意现在按计划做手术。」",
                            (Guided?"确认患者理解无误且自愿同意后记录；若患者拒绝须立即停止。":"请确认并记录患者当前手术意愿。")+Unreviewed,
                            "患者理解并同意继续","返回同意清单");
                    }
                    break;

                case ConsentPage.Refused:
                    intake.Content("已按患者意愿安全停止本轮手术",
                        "中止原因    患者听取说明后仍有顾虑，决定暂不手术并与家人商量\n护士        「已记录患者撤回同意的原因，本轮训练安全停止，不再进入后续步骤。」",
                        "本轮已保留完整问询与中止原因记录，请返回学习大厅查看复盘。",
                        "返回大厅复盘");
                    intake.Notice("本轮已保留完整问询与中止原因记录，请返回学习大厅查看复盘。",true);
                    break;

                case ConsentPage.Finished:
                    intake.Content("说明手术与知情同意完成",
                        ConsentStatus()+"\n下一步    S09  检查病灶并确认部位标记",
                        "可继续检查病灶与体表标记，或返回大厅查看本轮记录（病例仍未完成）。","继续 S09 部位标记","返回大厅复盘");
                    break;
            }
        }
    }
}
