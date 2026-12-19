#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

// TMB cue frames run at the selected rate. AVFX and reaction durations use 30 Hz.
public sealed class EffectTimeline
{
    readonly float fps, offset, preroll, effectsEnd;
    readonly int[] impacts;
    public IReadOnlyList<int> Impacts => impacts;
    public EffectPlacement? Placement { get; }
    public (Effect Fx,float Delay,EffectPlacement? Placement)[] Layers { get; }

    public EffectTimeline((Effect Fx,TimelineClip Event)[] loaded,int startFrame,float fps)
    {
        if (!float.IsFinite(fps) || fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps));
        this.fps=fps;
        offset=loaded.Length==0?0:(loaded[0].Event.Frame-startFrame)/fps;
        preroll=Math.Max(0,-offset);
        impacts=loaded.Where(x=>!x.Event.Friendly&&x.Event.Stage!="Cast"&&
            (x.Event.Stage=="Hit"||x.Fx.StartsOnTarget(x.Event.Placement)))
            .Select(x=>x.Event.Frame-startFrame).Distinct().Order()
            .Aggregate(new List<int>(),(hits,f)=>{if(hits.Count==0||f-hits[^1]>3)hits.Add(f);return hits;}).ToArray();
        Placement=loaded.FirstOrDefault().Event?.Placement;
        var layers=new List<(Effect,float,EffectPlacement?)>();
        for(int i=0;i<loaded.Length;i++)
        {
            var (fx,eventData)=loaded[i];
            float start=(eventData.Frame-startFrame)/fps-offset;
            if(i>0)layers.Add((fx,start*fps/30,eventData.Placement));
            // Repeat short cast loops until the release cue.
            if(eventData.CastFrames>0&&fx.Duration>=.25f)
                for(int j=1;j<=32&&(eventData.Frame+j*fx.Duration*30)<eventData.CastFrames;j++)
                    layers.Add((fx,start*fps/30+j*fx.Duration,eventData.Placement));
        }
        Layers=layers.ToArray();
        // Keep the final PAP pose until the last event and its particle tail have finished.
        effectsEnd=loaded.Select(x=>(x.Event.Frame-startFrame)/fps+Math.Max(x.Event.Frames,x.Fx.Duration*30)/fps).DefaultIfEmpty().Max();
        foreach(var (fx,delay,_) in layers)effectsEnd=Math.Max(effectsEnd,offset+(delay+fx.Duration)*30/fps);
    }

    public static float Length(float motionEnd,float effectEnd,float leadIn) => Math.Max(motionEnd,effectEnd)+leadIn;
    public float EndTime(float motionEnd,float reactionDuration,bool showTarget)
    {
        float tail=showTarget&&impacts.Length!=0?(impacts[^1]+reactionDuration*30)/fps:0;
        return Length(motionEnd,Math.Max(effectsEnd,tail),preroll);
    }
    public float EffectTime(float seconds) => (seconds-offset-preroll)*fps/30;
    public float MotionTime(float seconds,float duration) => Math.Clamp(seconds-preroll,0,duration);
    public float Visibility(float seconds,int origin,VisibilityCue[] cues)
    {
        float frame=(seconds-preroll)*fps+origin;
        float value=1;
        foreach(var cue in cues)
            if(frame>=cue.Frame&&frame<cue.Frame+cue.Frames)value=cue.Sample(frame);
        return value;
    }
    public void SampleTarget(Motion target,float seconds)
    {
        float frame=(seconds-preroll)*fps;
        int hit=Array.FindLastIndex(impacts,f=>f<=frame);
        target.Sample((seconds*fps/30)%target.Duration,hit<0?-1:(frame-impacts[hit])/30);
    }
}
