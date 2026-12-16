using System;
using System.Collections;
using Godot;

namespace HowFrame
{
    /// <summary>相机效果：震动与顿帧。震动写在相机的偏移属性上，不影响相机本身的位置和跟随逻辑。</summary>
    public static class CameraEffect
    {
        private static readonly FastNoiseLite Noise = new() { Frequency = 0.02f };
        private static Coroutine _shake;
        private static Coroutine _hitStop;
        private static float _trauma;

        /// <summary>震动强度的全局倍率，0 为关闭（可接到设置里的"屏幕震动"选项）</summary>
        public static float ShakeScale = 1f;

        /// <summary>震动当前相机（自动识别 3D / 2D）。叠加时取更强的一次，不会越叠越晃。</summary>
        /// <param name="intensity">3D 约 0.1~1，2D 为像素</param>
        public static void Shake(float duration = 0.2f, float intensity = 0.1f, float frequency = 25f)
        {
            if (ShakeScale <= 0f || intensity < _trauma) return;
            HowRoot.Instance.StopCoroutine(_shake);
            _shake = HowRoot.Instance.StartCoroutine(ShakeRoutine(duration, intensity, frequency));
        }

        /// <summary>顿帧：短暂把游戏速度降到 scale，再恢复到 1</summary>
        public static void HitStop(float duration = 0.06f, float scale = 0.05f)
        {
            if (Engine.TimeScale < 0.99 && _hitStop is not { Finished: false }) return; // 慢动作或暂停期间不打断
            HowRoot.Instance.StopCoroutine(_hitStop);
            _hitStop = HowRoot.Instance.StartCoroutine(HitStopRoutine(duration, scale));
        }

        private static IEnumerator HitStopRoutine(float duration, float scale)
        {
            Engine.TimeScale = scale;
            yield return new WaitForSecondsRealtime(duration);
            Engine.TimeScale = 1.0;
        }

        private static IEnumerator ShakeRoutine(float duration, float intensity, float frequency)
        {
            ulong start = Time.GetTicksMsec();
            while (true)
            {
                float elapsed = (Time.GetTicksMsec() - start) / 1000f;
                if (elapsed >= duration) break;
                float fade = 1f - elapsed / duration;
                _trauma = intensity * fade;
                float t = elapsed * frequency * 50f;
                SetOffset(new Vector2(Noise.GetNoise2D(t, 0f), Noise.GetNoise2D(t, 999f)) * 2f * _trauma * fade * ShakeScale);
                yield return null;
            }
            _trauma = 0f;
            SetOffset(Vector2.Zero);
        }

        private static void SetOffset(Vector2 offset)
        {
            var root = HowRoot.Tree.Root;
            if (root.GetCamera3D() is { } camera3D) (camera3D.HOffset, camera3D.VOffset) = (offset.X, offset.Y);
            if (root.GetCamera2D() is { } camera2D) camera2D.Offset = offset;
        }
    }
}
