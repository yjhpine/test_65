using UnityEngine;
namespace ActionPlatformer.Presentation
{
    internal static class EffectProfileValidation
    {
        public static bool Frames(Sprite[] frames) { if(frames==null)return true; foreach(var f in frames)if(f==null)return false; return true; }
        public static bool Positive(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value>0;
        public static bool Valid(PlayerVfxProfile p) => Frames(p.ComboSlash1Frames)&&Frames(p.ComboSlash2Frames)&&Frames(p.ComboSlash3Frames)&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Side,0,false))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Side,0,true))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Side,1,false))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Side,1,true))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Air,0,false))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Air,0,true))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Air,1,false))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Air,1,true))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Lift,0,false))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Lift,0,true))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Emergence,0,false))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Emergence,0,true))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Slam,0,false))&&Frames(p.TrailSlashFrames(ActionPlatformer.Player.PlayerAttack.Slam,0,true))&&Frames(p.BasicAttackEffectFrames)&&Frames(p.GlitchEffectFrames)&&Frames(p.JumpDustFrames)&&Frames(p.GroundDustFrames)&&Frames(p.HitImpactFrames)&&Frames(p.FinisherImpactFrames)&&Frames(p.HitDebrisFrames)&&Frames(p.KillShatterFrames)&&Positive(p.ContactBurstFps)&&Frames(p.GlitchMarkerReadyFrames)&&Frames(p.GlitchMarkerBlockedFrames)&&Positive(p.GlitchMarkerFps)&&Frames(p.GlitchStreakFrames)&&Positive(p.GlitchStreakFps)&&p.GlitchStreakDrawTime>=0f&&Positive(p.BasicAttackEffectSize)&&Positive(p.GlitchEffectSize)&&Positive(p.GlitchEffectFps)&&Positive(p.GlitchTrailSpacing)&&Positive(p.GlitchTrailInterval)&&Frames(p.LockOnFrames)&&Positive(p.LockOnFps)&&Frames(p.StrongSlashFrames)&&Frames(p.StrongUpSlashFrames)&&Positive(p.StrongSlashFps)&&Frames(p.GroundArcFrames(0))&&Frames(p.GroundArcFrames(1))&&Frames(p.GroundArcFrames(2))&&Frames(p.AttackArcFrames(ActionPlatformer.Player.PlayerAttack.Air,1))&&Frames(p.AttackArcFrames(ActionPlatformer.Player.PlayerAttack.Lift,0))&&Frames(p.AttackArcFrames(ActionPlatformer.Player.PlayerAttack.Emergence,0))&&Frames(p.AttackArcFrames(ActionPlatformer.Player.PlayerAttack.Slam,0))&&Positive(p.GroundArcFps)&&Frames(p.ChargeGatherFrames);
        public static bool Valid(AttackZoneProfile p)
        {
            if(p.Frames==null || p.Frames.Length==0 || !Positive(p.Fps) || p.StartAlpha>p.ImpactAlpha)return false;
            foreach(var f in p.Frames)if(f==null || f.border==Vector4.zero)return false;
            return true;
        }
        public static bool Valid(EnemyVfxProfile p)
        {
            bool empty=(p.StartFrames==null||p.StartFrames.Length==0)&&(p.BodyFrames==null||p.BodyFrames.Length==0)&&(p.EndFrames==null||p.EndFrames.Length==0)&&p.BeamMaterial==null;
            return empty || (p.HasLaser && Frames(p.StartFrames)&&Frames(p.BodyFrames)&&Frames(p.EndFrames));
        }
    }
}
