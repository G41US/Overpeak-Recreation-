using UnityEngine;
using System;

// Separate earned-points wallet; reputation itself remains the player's running score.
// The suit titles are the original 0.72 references; palette values are new interpretations.
public static class PeakProgression
{
    public sealed class Suit
    {
        public readonly string Name,Id;
        public readonly int Cost;
        public readonly Color Body,Accent,Cape,Lining;
        internal Suit(string name,string id,int cost,uint body,uint accent,uint cape,uint lining)
        {Name=name;Id=id;Cost=cost;Body=Hex(body);Accent=Hex(accent);Cape=Hex(cape);Lining=Hex(lining);}
    }
    public sealed class Skill
    {
        public readonly string Name,Description,Id;
        public readonly int BaseCost,MaxLevel;
        internal Skill(string name,string description,string id,int baseCost,int maxLevel=3)
        {Name=name;Description=description;Id=id;BaseCost=baseCost;MaxLevel=maxLevel;}
    }
    static Color Hex(uint v)=>new Color(((v>>16)&255)/255f,((v>>8)&255)/255f,(v&255)/255f);
    static readonly Suit[] suits={
        new Suit("Default","default",0,0xffffff,0xffffff,0x101215,0x9b1622),
        new Suit("Blank","blank",25,0xd8dbdf,0x292e36,0xc7ccd3,0x414850),
        new Suit("Bleak","bleak",60,0x272626,0x979b9c,0x111215,0x454647),
        new Suit("Conqueror","conqueror",90,0x9a6e30,0xe5c170,0x672c25,0x9c2a2f),
        new Suit("Cosmic","cosmic",110,0x313d4b,0xd4e6e9,0x342644,0x7a708d),
        new Suit("Doomed","doomed",70,0x292829,0x963838,0x151519,0x5e202a),
        new Suit("JFieldway","jfieldway",50,0x9c9fa1,0xe0e0dc,0x3d4548,0x737c80),
        new Suit("MightyPeak","mightypeak",100,0x929699,0x9f2130,0x8d2231,0xaf2639),
        new Suit("Outlander","outlander",65,0xb9bec4,0x272b31,0x35383c,0x666d75),
        new Suit("Peak 2099","peak2099",130,0x313f47,0x8c9ba2,0x27333a,0x4e7d89),
        new Suit("PeakBurn","peakburn",95,0x576e7f,0x8f2c2f,0x8b282a,0xab3f39),
        new Suit("PeakClause","peakclause",40,0xb6243a,0xf4e9d8,0xbe3040,0xe5dcd0),
        new Suit("PeakUnit01","peakunit01",120,0x585c60,0xb1b7bc,0x272a2d,0x656c72),
        new Suit("Rogue","rogue",75,0x344d6a,0xb8a486,0x292623,0x795747)
    };
    static readonly Skill[] skills={
        new Skill("Speed Flight","+10% flight speed per level","flight",30),
        new Skill("Melee Combat","+15% punch damage per level","melee",30),
        new Skill("Charge Punch","+20% charged punch damage per level","charge",45),
        new Skill("Thermal Beam","+18% eye laser damage per level","beam",40),
        new Skill("Health","+20 shield capacity per level","health",35),
        new Skill("Force Blow","+12% throw strength per level","lift",30),
        new Skill("Resistance","6% less incoming damage per level","resist",40)
    };
    const string Prefix="peak.wardrobe.v1.";
    public static event Action Changed;
    public static int SuitCount=>suits.Length;
    public static int SkillCount=>skills.Length;
    public static Suit SuitAt(int i)=>suits[Mathf.Clamp(i,0,suits.Length-1)];
    public static Skill SkillAt(int i)=>skills[Mathf.Clamp(i,0,skills.Length-1)];
    static bool SuitIndex(int i)=>i>=0&&i<suits.Length;
    static bool SkillIndex(int i)=>i>=0&&i<skills.Length;
    public static bool IsSuitUnlocked(int i)=> SuitIndex(i)&&(i==0||PlayerPrefs.GetInt(Prefix+"suit."+suits[i].Id,0)==1);
    public static int EquippedSuit {get{int i=PlayerPrefs.GetInt(Prefix+"equipped",0);return IsSuitUnlocked(i)?i:0;}}
    static int[] levels; // flight and shield ask every frame, too often for PlayerPrefs
    public static int SkillLevel(int i)
    {
        if(!SkillIndex(i))return 0;
        if(levels==null){levels=new int[skills.Length];for(int k=0;k<levels.Length;k++)levels[k]=Mathf.Clamp(PlayerPrefs.GetInt(Prefix+"skill."+skills[k].Id,0),0,skills[k].MaxLevel);}
        return levels[i];
    }
    public static int UpgradeCost(int i)=>SkillIndex(i)&&SkillLevel(i)<skills[i].MaxLevel?skills[i].BaseCost*(SkillLevel(i)+1):0;
    public static float FlightMultiplier=>1+.10f*SkillLevel(0);
    public static float MeleeMultiplier=>1+.15f*SkillLevel(1);
    public static float ChargeMultiplier=>1+.20f*SkillLevel(2);
    public static float LaserMultiplier=>1+.18f*SkillLevel(3);
    public static int MaxShield=>100+20*SkillLevel(4);
    public static float LiftMultiplier=>1+.12f*SkillLevel(5);
    public static float DamageTakenMultiplier=>1-.06f*SkillLevel(6);
    public static int PointBalance=>Mathf.Max(0,PlayerPrefs.GetInt(Prefix+"balance",0));
    public static void SyncReputation(int rep)
    {
        rep=Mathf.Max(0,rep);
        int seen=Mathf.Max(0,PlayerPrefs.GetInt(Prefix+"seen",0));
        if(rep==seen&&PlayerPrefs.HasKey(Prefix+"seen"))return;
        // Positive deltas represent gameplay awards; lowering rep does not revoke previously minted points.
        long total=(long)PointBalance+Mathf.Max(0,rep-seen);
        PlayerPrefs.SetInt(Prefix+"balance",(int)Math.Min(total,int.MaxValue));
        PlayerPrefs.SetInt(Prefix+"seen",rep);PlayerPrefs.Save();
    }
    public static int AvailablePoints(int rep){SyncReputation(rep);return PointBalance;}
    public static bool TryEquipSuit(int i,int rep,out string reason)
    {
        if(!SuitIndex(i)){reason="Unknown suit";return false;}
        SyncReputation(rep);
        if(!IsSuitUnlocked(i))
        {
            int cost=suits[i].Cost;if(PointBalance<cost){reason="Earn "+(cost-PointBalance)+" more points";return false;}
            PlayerPrefs.SetInt(Prefix+"balance",PointBalance-cost);PlayerPrefs.SetInt(Prefix+"suit."+suits[i].Id,1);
        }
        PlayerPrefs.SetInt(Prefix+"equipped",i);PlayerPrefs.Save();reason=suits[i].Name+" equipped";Changed?.Invoke();return true;
    }
    public static bool TryUpgradeSkill(int i,int rep,out string reason)
    {
        if(!SkillIndex(i)){reason="Unknown skill";return false;}
        SyncReputation(rep);int lv=SkillLevel(i),cost=UpgradeCost(i);
        if(lv>=skills[i].MaxLevel){reason="Max level";return false;}
        if(PointBalance<cost){reason="Earn "+(cost-PointBalance)+" more points";return false;}
        PlayerPrefs.SetInt(Prefix+"balance",PointBalance-cost);PlayerPrefs.SetInt(Prefix+"skill."+skills[i].Id,lv+1);levels=null;
        PlayerPrefs.Save();reason=skills[i].Name+" level "+(lv+1);Changed?.Invoke();return true;
    }
#if PEAK_AUTOTEST
    // Runs only in desktop CI. Preserve every touched preference and restore it even on failure.
    public static bool VerifyProgression()
    {
        var keys=new[]{Prefix+"seen",Prefix+"balance",Prefix+"equipped",Prefix+"suit.bleak",Prefix+"skill.flight"};
        var existed=new bool[keys.Length];var values=new int[keys.Length];
        for(int i=0;i<keys.Length;i++){existed[i]=PlayerPrefs.HasKey(keys[i]);values[i]=PlayerPrefs.GetInt(keys[i]);PlayerPrefs.DeleteKey(keys[i]);}
        levels=null;
        try
        {
            if(SuitCount!=14||SkillCount!=7||EquippedSuit!=0||!IsSuitUnlocked(0)||IsSuitUnlocked(2))return false;
            if(AvailablePoints(100)!=100||AvailablePoints(100)!=100)return false;
            if(!TryEquipSuit(2,100,out _)||EquippedSuit!=2||PointBalance!=40)return false;
            if(!TryEquipSuit(2,100,out _)||PointBalance!=40)return false;
            if(!TryUpgradeSkill(0,100,out _)||SkillLevel(0)!=1||PointBalance!=10||Mathf.Abs(FlightMultiplier-1.10f)>.0001f)return false;
            if(TryUpgradeSkill(0,100,out _)||TryEquipSuit(5,100,out _))return false;
            SyncReputation(80);if(PointBalance!=10)return false;
            SyncReputation(100);if(PointBalance!=30)return false;
            SyncReputation(1000);
            if(!TryUpgradeSkill(0,1000,out _)||!TryUpgradeSkill(0,1000,out _)||SkillLevel(0)!=3||UpgradeCost(0)!=0||Mathf.Abs(FlightMultiplier-1.3f)>.0001f)return false;
            int before=PointBalance;
            if(TryUpgradeSkill(0,1000,out _)||PointBalance!=before||PlayerPrefs.GetInt(Prefix+"skill.flight")!=3)return false;
            if(!TryEquipSuit(0,1000,out _)||EquippedSuit!=0||PointBalance!=before||!IsSuitUnlocked(2))return false;
            for(int i=0;i<SuitCount;i++)if(!Resources.Load<Texture2D>("Wardrobe/Icons/"+SuitAt(i).Id))return false;
            Debug.Log("PeakWardrobe: 14 original design icons and earned-points purchase/skill tests OK");return true;
        }
        finally
        {
            for(int i=0;i<keys.Length;i++)if(existed[i])PlayerPrefs.SetInt(keys[i],values[i]);else PlayerPrefs.DeleteKey(keys[i]);
            levels=null;PlayerPrefs.Save();Changed?.Invoke();
        }
    }
#endif

}
