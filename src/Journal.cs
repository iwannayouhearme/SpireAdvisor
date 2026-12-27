using System.Text.Json;
namespace SpireAdvisor;

public sealed class Preferences
{
    public bool[] Show {get;set;}=Enumerable.Repeat(true,8).ToArray();
    public int[] Keys {get;set;}=[6,7,8,9,4];
    public int Style {get;set;}
    public int Font {get;set;}
    public int Offset {get;set;}
    public int Opacity {get;set;}=95;
    public bool Record {get;set;}
    public bool Valid()=>Show is {Length:8} && Keys is {Length:5} && Keys.All(k=>k>=1 && k<=9)
        && Keys.Distinct().Count()==5 && Style is >=-1 and <=1 && Font is >=-4 and <=4
        && Offset is >=-80 and <=80 && Opacity is >=35 and <=100;
    public bool Normalize()
    {
        if (Keys is {Length:4} && Keys.All(k=>k>=1 && k<=9) && Keys.Distinct().Count()==4)
        {
            int fallback = new[]{4,3,2,1,5,6,7,8,9}.First(k=>!Keys.Contains(k));
            Keys = [..Keys, fallback];
        }
        return Valid();
    }
    public void Rotate(int index,int delta)
    {
        int k=Keys[index];
        do k=(k+8+delta)%9+1; while(Keys.Contains(k));
        Keys[index]=k;
    }
}

public record FloorLog(int Floor,string[] Taken,string[] Passed,string[] Removed,int Damage,string Advice="",string Room="",bool Skip=false);
public record Session(string Key,long Start,string Hero,string Build,FloorLog[] Floors,bool? Won=null,string Cause="",bool Abandoned=false);
public record WinRate(string Hero,string Build,int Count,int Wins,int Pending,int Abandoned=0);
public static class Journal
{
    public static Session[] Merge(Session[] list,Session next)
    {
        if (next.Won==null && !next.Abandoned && list.Any(s=>s.Key==next.Key && (s.Won!=null || s.Abandoned))) return list;
        return list.Where(s=>s.Key!=next.Key).Append(next).OrderByDescending(s=>s.Start).ToArray();
    }

    public static WinRate[] Rates(Session[] list)=>list.GroupBy(s=>(s.Hero,s.Build))
        .Select(g=>new WinRate(g.Key.Hero,g.Key.Build,g.Count(x=>x.Won!=null),
            g.Count(x=>x.Won==true),g.Count(x=>x.Won==null && !x.Abandoned),g.Count(x=>x.Won==null && x.Abandoned))).ToArray();

    public static T Read<T>(string path,T fallback) where T:class =>
        File.Exists(path)?JsonSerializer.Deserialize<T>(File.ReadAllText(path))??fallback:fallback;

    public static void Save<T>(string path,T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path+".tmp",JsonSerializer.Serialize(data));
        File.Move(path+".tmp",path,true);
    }
}
