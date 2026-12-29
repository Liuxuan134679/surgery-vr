using System;
using UnityEngine;
using UnityEngine.UI;
using static ShuQi.VR.ProcedureCheckpoint;

namespace ShuQi.VR
{
    internal static class TrainingSummary
    {
        internal struct Row
        {
            internal int required,done,errors,issues,corrections,helps;
            internal float seconds;
        }

        internal static readonly string[] Categories={"核查","无菌","器械","组织操作","沟通"};
        // 每一步只归入一类，避免同一事件被重复统计。异常与操作错误分列。
        internal static int Category(int n)
        {
            switch(n)
            {
                case 13:case 14:case 15:case 16:case 18:case 19:case 20:case 21:case 48:case 49:case 52:return 1;
                case 11:case 17:case 27:case 39:case 40:case 42:case 45:case 47:case 51:return 2;
                case 9:case 10:case 23:case 28:case 29:case 30:case 31:case 32:case 33:case 34:case 35:
                case 37:case 38:case 41:case 43:case 44:case 46:case 53:return 3;
                case 7:case 8:case 25:case 54:case 55:case 56:case 58:return 4;
                default:return 0;
            }
        }
        // 同一针可能有多次完成记录，只计入对应的一个位置。
        static int StitchBit(string message)
        {
            if(message==null || message.Length<5 || !message.StartsWith("表层 ",StringComparison.Ordinal) || message[4]!=' ') return 0;
            int index=message[3]-'1';
            return index>=0 && index<3 ? 1<<index : 0;
        }

        internal static Row[] Build(TrainingRecord record,out bool skipped)
        {
            int batch=record.practiceBatch;
            int start=batch>0?Starts[batch]:5,end=batch>0?Starts[batch+1]:60;
            var rows=new Row[Categories.Length];
            var completed=new int[end];
            skipped=false;
            foreach(var entry in record.events)
            {
                int n=Number(entry.step);
                if(n<start || n>=end) continue;
                ref Row row=ref rows[Category(n)];
                switch(entry.kind)
                {
                    case "错误": row.errors++; break;
                    case "异常": case "返工": row.issues++; break;
                    case "纠正": row.corrections++; break;
                    case "求助": row.helps++; break;
                    case "不适用": if(n==41) skipped=true; break;
                    case "结束": if(n==59) completed[n]=1; break;
                    case "完成":
                        if(n>=42 && n<=45) completed[n]|=StitchBit(entry.message);
                        else if(n!=59) completed[n]=1;
                        break;
                }
            }
            for(int n=start;n<end;n++)
            {
                ref Row row=ref rows[Category(n)];
                if(record.stepSeconds?.Length==60) row.seconds+=record.stepSeconds[n];
                if(n==41 && skipped) continue;
                row.required++;
                if(completed[n]==(n>=42 && n<=45 ? 7 : 1)) row.done++;
            }
            return rows;
        }
    }

    public sealed partial class LearningHallController
    {
        readonly Text[,] totals=new Text[TrainingSummary.Categories.Length,7];
        Text summaryHeader,summaryFooter,saveState;
        Button confirmSave,summaryHome,summaryQuit;

        void BuildSummary(Transform panel)
        {
            summaryHeader=Label(panel,"SummaryTitle",0,321,2010,85,37);
            string[] names={"环节","已完成","错误","异常","纠正","求助","用时"};
            int[] columns={-834,-500,-225,12,246,482,801};
            for(int row=-1;row<TrainingSummary.Categories.Length;row++)
            {
                int y=218-(row+1)*75;
                if(row>=0 && row%2==0)
                {
                    var stripe=Box(panel,"Row",0,y,1970,70).gameObject.AddComponent<Image>();
                    stripe.raycastTarget=false;
                    stripe.color=new Color(.09f,.25f,.31f,.65f);
                }
                for(int i=0;i<7;i++)
                {
                    var cell=Label(panel,"Cell"+row+"-"+i,columns[i],y,i==0||i==6?309:221,70,39,row<0?names[i]:"");
                    if(row<0 || i==0) cell.color=LightBlue;
                    if(row>=0) totals[row,i]=cell;
                }
            }
            summaryFooter=Label(panel,"ScopeAndTime",0,-236,2030,79,33);
            saveState=Label(panel,"SaveStatus",0,-327,2010,80,37);
            confirmSave=ActionButton(panel,"ConfirmSave","确认本地保存",-676,-442,611,ConfirmLocal,96);
            summaryHome=ActionButton(panel,"SummaryHome","返回主页",0,-442,611,()=>{ if(summaryHome.interactable) ShowHome(); },96);
            summaryQuit=ActionButton(panel,"SummaryQuit","保存并退出",676,-442,611,()=>{
                if(!summaryQuit.interactable) return;
                rig.Pause(); rig.SaveAndQuit();
            },96);
            confirmSave.image.color=Selected;
        }

        void RenderSummary(TrainingRecord r)
        {
            summaryHeader.text=r.mode+Scope(r)+"    "+r.status+"    /    有效时长 "+r.elapsedSeconds.ToString("F1")+" 秒\n"+r.id;
            int batch=r.practiceBatch;
            int start=batch>0?Starts[batch]:5,end=batch>0?Starts[batch+1]:60;
            var rows=TrainingSummary.Build(r,out bool skipped);
            for(int row=0;row<rows.Length;row++)
            {
                var data=rows[row];
                totals[row,0].text=TrainingSummary.Categories[row];
                totals[row,1].text=data.required==0?"—":data.done+" / "+data.required;
                totals[row,2].text=data.errors.ToString();
                totals[row,3].text=data.issues.ToString();
                totals[row,4].text=data.corrections.ToString();
                totals[row,5].text=data.helps.ToString();
                totals[row,6].text=r.stepSeconds?.Length==60 && data.required>0?data.seconds.ToString("F1")+" 秒":"—";
            }
            summaryFooter.text=Code(start)+"–"+Code(end-1)+"    按步骤统计"+(skipped?"，S41 不适用已排除":"")+
                "    /    分类用时不含转场    /    仅回顾训练过程，不评定临床能力";
            saveState.color=LightBlue;
            saveState.text="请确认将记录保存到本机。";
            confirmSave.GetComponentInChildren<Text>().text="确认本地保存";
            summaryHome.interactable=summaryQuit.interactable=false;
        }

        void ConfirmLocal()
        {
            bool saved=HallRecords.SaveAll();
            summaryHome.interactable=summaryQuit.interactable=saved;
            confirmSave.GetComponentInChildren<Text>().text=saved?"再次保存":"重试保存";
            saveState.color=saved?LightBlue:GoldText;
            saveState.text=saved?"本地保存成功，已校验。可以返回主页或退出。":"保存失败，记录仍在内存中。"+Short(HallRecords.LastError??"",42);
        }
    }
}
