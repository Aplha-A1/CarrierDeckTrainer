using System;
using System.Linq;
using CarrierDeckTrainer;

internal static class RulesTests {
    static int checks;
    static void Check(bool ok,string message) {
        if(!ok)throw new Exception(message);checks++;
    }
    static void CheckGroundCrew() {
        foreach(int type in Enumerable.Range(-1,16).Concat(new[]{int.MinValue,int.MaxValue})) {
            Check(Operations.MatchesUnit(type,false)==(type>=1 && type<=11),"aircraft classification");
            Check(Operations.MatchesUnit(type,true)==(type==12),"cargo vehicle classification");
        }
        int[] rates={2,5,10,20,50,100};
        foreach(float basis in new[]{4.25f,4.5f,5f,5.75f}) {
            foreach(int rate in rates.Concat(rates.Reverse())) {
                float speed=GroundCrew.Speed(basis,rate);
                Check(Math.Abs(speed-Math.Min(90f,basis*rate))<.0001f,"crew rate and cap");
                Check(GroundCrew.Speed(speed,rate)==0f,"already scaled speed rejected as base");
            }
        }
        foreach(float invalid in new[]{float.NaN,float.NegativeInfinity,float.PositiveInfinity,-1f,0f,4.249f,5.751f,90f})
            Check(GroundCrew.Speed(invalid,10)==0f,"invalid crew speed");
        foreach(int invalid in new[]{int.MinValue,-1,0,1,3,99,101,int.MaxValue})
            Check(GroundCrew.Speed(5f,invalid)==0f,"invalid crew rate");
    }

    static void CheckFeatureStates() {
        var initial=new Snapshot();
        Check(initial.Enabled.Length==7 && initial.Pending.Length==7 && initial.Detail.Length==7,"seven features");
        Check(initial.Requested==0 && !initial.Enabled.Any(x=>x) && !initial.Pending.Any(x=>x),"all off by default");
        for(int mask=0;mask<128;mask++) {
            Check(Snapshot.Toggle(mask,7)==127 && Snapshot.Toggle(mask,8)==0,"F8/F9 all seven");
            for(int i=0;i<7;i++) {
                int next=Snapshot.Toggle(mask,i);
                Check(next==(mask^(1<<i)) && Snapshot.Toggle(next,i)==mask,"independent reversible switch");
            }
            var view=new Snapshot{Requested=mask,Ready=true};
            for(int index=0;index<7;index++)
                if((mask&(1<<index))!=0)view.Show(index,index<2,"state");
            for(int index=0;index<7;index++) {
                bool requested=(mask&(1<<index))!=0;
                Check(view.Enabled[index]==(requested && index<2) && view.Pending[index]==(requested && index>=2),
                      "paused display state "+mask);
            }
            string paused=view.Key;
            for(int speed=2;speed<7;speed++)if((mask&(1<<speed))!=0) {
                view.Show(speed,true,"state");
                Check(view.Enabled[speed] && !view.Pending[speed] && paused!=view.Key,"speed activation is observable");
                view.Show(speed,false,"state");
                Check(paused==view.Key,"speed waiting state restored");
            }
        }
    }

    static int Main() {
        try {
            CheckGroundCrew();
            CheckFeatureStates();
            foreach(int rate in new[]{2,5,10,20,50,100}) {
                foreach(float frame in new[]{1f/30,1f/60,1f/144}) {
                    foreach(float length in new[]{.09f,.6f,3f,5f,8f,10f}) {
                        float elapsed=0;
                        int ticks=0;
                        while(elapsed+frame<length && ticks++<2000) {
                            float game=elapsed+frame;
                            float next=Pacing.Step(elapsed,game,length,rate,.145f);
                            Check(next>=game && next<length,"must leave terminal update to game");
                            Check(next-elapsed<=.14501f,"taxi step");
                            Check(Pacing.Step(next,next,length,rate,.145f)==next,"pause");
                            elapsed=next;
                        }
                        Check(ticks<2000,"eventually finish");
                    }
                    Check(Math.Abs(Pacing.Step(0,frame,8,rate,8)-frame*rate)<.0001f,"prep rate");
                }
            }
            foreach(int rate in new[]{2,5,10,20,50,100}) {
                foreach(float fps in new[]{20f,30f,60f,90f,144f,240f})
                foreach(float delay in new[]{1,2,3,7})
                foreach(float cap in new[]{.18f,.35f})
                foreach(float duration in new[]{.015f,.10f,.25f,.53f,.9f,1.25f,3f,5f,8f}) {
                    float elapsed=0,dt=delay/fps;
                    for(int n=0;n<2500 && elapsed+dt<duration;n++){
                        float original=elapsed+dt;
                        float end=original<.25f?Math.Min(.25f,duration):duration;
                        float next=Pacing.Step(elapsed,original,end,rate,cap);
                        Check(next>=original && next<end && next-elapsed<=Math.Max(cap,dt)+.00001f,"vehicle end, turn and step");
                        elapsed=next;
                    }
                    Check(elapsed+dt>=duration,"vehicle eventually reaches endpoint");
                }
            }
            Check(Pacing.Step(1,.1f,3,20,1)==.1f,"reused timer");
            Check(Pacing.Step(.2f,.21f,3,1,1)==.21f,"off");
            Check(Pacing.Step(.2f,.21f,3,999,1)==.21f,"bad rate");
            Check(Pacing.Step(.2f,.21f,float.NaN,20,1)==.21f,"bad duration");
            Check(Pacing.Step(0,.7f,3,10,2)==.7f,"no wall time catch-up");
            Check(!Protection.Safe(BitConverter.GetBytes(-1),true),"negative damage");
            Check(Protection.Safe(BitConverter.GetBytes(5),true),"hull");
            foreach(float number in new[]{5f,25f,float.NaN,float.PositiveInfinity,-1f,0f}){
                var b=BitConverter.GetBytes(number).Concat(BitConverter.GetBytes(25f)).ToArray();
                Check(Protection.Safe(b,false)==(number>=0 && number<=25),"damage range");
            }
            Console.WriteLine("Rules: {0} checks passed. Offline timing, unit, speed and state tests.",checks);
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
}
