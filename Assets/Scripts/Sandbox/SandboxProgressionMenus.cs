using UnityEngine;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private int skillFlight,skillPunch,skillBeam,skillSpent;
        private void LoadSkills(){skillFlight=PlayerPrefs.GetInt("PeakFlightSkill");skillPunch=PlayerPrefs.GetInt("PeakPunchSkill");skillBeam=PlayerPrefs.GetInt("PeakBeamSkill");skillSpent=PlayerPrefs.GetInt("PeakSpent");}
        private void OpenSkillsMenu()
        {
            if(gameMenu!=null){Destroy(gameMenu.gameObject);gameMenu=null;}
            paused=true;ResetTouch();ascend=descend=sprint=false;
            MakeMenu("SKILLS   /   "+Mathf.Max(0,score/200-skillSpent)+" POINTS");
            MenuChoice("FLIGHT  •  "+skillFlight+"/5",132,()=>BuySkill(0));
            MenuChoice("POWER PUNCH  •  "+skillPunch+"/5",56,()=>BuySkill(1));
            MenuChoice("ENERGY BEAM  •  "+skillBeam+"/5",-20,()=>BuySkill(2));
            MenuChoice("Earn one point per 200 score",-96,()=>{});
            MenuChoice("BACK",-162,CloseGameMenu);
        }
        private void BuySkill(int id)
        {
            if(score/200<=skillSpent)return;
            if(id==0&&skillFlight<5)skillFlight++;else if(id==1&&skillPunch<5)skillPunch++;else if(id==2&&skillBeam<5)skillBeam++;else return;
            skillSpent++;PlayerPrefs.SetInt("PeakFlightSkill",skillFlight);PlayerPrefs.SetInt("PeakPunchSkill",skillPunch);PlayerPrefs.SetInt("PeakBeamSkill",skillBeam);PlayerPrefs.SetInt("PeakSpent",skillSpent);PlayerPrefs.Save();OpenSkillsMenu();
        }
        private void OpenTutorialMenu()
        {
            if(gameMenu!=null){Destroy(gameMenu.gameObject);gameMenu=null;}
            paused=true;ResetTouch();ascend=descend=sprint=false;
            MakeMenu("FLIGHT & COMBAT GUIDE");
            MenuChoice("MOVEMENT / CAMERA",132,()=>ShowGuide("Move with the left stick. Drag the right screen to look."));
            MenuChoice("HOVER / FLIGHT",56,()=>ShowGuide("Tap FLY to hover. Push forward to fly; release the stick to return upright."));
            MenuChoice("TURBO / LANDING",-20,()=>ShowGuide("Hold BOOST while moving. UP and DOWN change altitude. Tap LAND to descend."));
            MenuChoice("COMBAT / SKILLS",-96,()=>ShowGuide("Punch nearby hostiles, aim and use BEAM at range. Earn points to upgrade skills."));
            MenuChoice("BACK",-162,CloseGameMenu);
        }
        private void ShowGuide(string description)
        {
            if(gameMenu!=null){Destroy(gameMenu.gameObject);gameMenu=null;}
            MakeMenu("FIELD GUIDE");var p=Panel("Guide text",Vector2.one*.5f,new Vector2(360,230),Vector2.zero,new Color(.08f,.12f,.18f));
            p.SetParent(gameMenu,false);p.anchorMin=p.anchorMax=Vector2.one*.5f;p.anchoredPosition=new Vector2(0,28);Label(p,description,23);
            MenuChoice("BACK",-162,OpenTutorialMenu);
        }
    }
}
