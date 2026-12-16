using System;
using System.Collections;
using System.Collections.Generic;
using Godot;

namespace HowFrame
{
    /// <summary>
    /// 音频管理：Music（循环、可淡出）/ Sound（一次性、播放器池化）两类，分别走 Music 与 Sound 音频总线，总线不存在时自动创建。
    /// 音频按文件名从 AssetAssistant 缓存里取。传入 father 时在该节点的位置播放（自动区分 2D / 3D）。
    /// </summary>
    public static class AudioManager
    {
        public const string MusicBus = "Music";
        public const string SoundBus = "Sound";

        /// <summary>同时播放的音效上限，超出时忽略新的音效</summary>
        public static int MaxSounds = 48;

        private static readonly Dictionary<string, Voice> MusicVoices = new();
        private static readonly Stack<Voice>[] Free = { new(), new(), new() };
        private static readonly HashSet<string> SoundCheck = new(); // 同一音效同一帧只播一次
        private static int _activeSounds;
        private static Node _root;

        /// <summary>抹平三种播放器的接口差异</summary>
        private sealed class Voice
        {
            public Node Player;
            public int Kind; // 0 = 无位置, 1 = 2D, 2 = 3D
            public bool IsSound;

            public bool Valid => GodotObject.IsInstanceValid(Player);

            public float Volume
            {
                get => Player switch { AudioStreamPlayer p => p.VolumeLinear, AudioStreamPlayer2D p => p.VolumeLinear, AudioStreamPlayer3D p => p.VolumeLinear, _ => 0f };
                set
                {
                    switch (Player)
                    {
                        case AudioStreamPlayer p: p.VolumeLinear = value; break;
                        case AudioStreamPlayer2D p: p.VolumeLinear = value; break;
                        case AudioStreamPlayer3D p: p.VolumeLinear = value; break;
                    }
                }
            }

            public void Play(AudioStream stream, string bus, float pitch)
            {
                switch (Player)
                {
                    case AudioStreamPlayer p: p.Stream = stream; p.Bus = bus; p.PitchScale = pitch; p.Play(); break;
                    case AudioStreamPlayer2D p: p.Stream = stream; p.Bus = bus; p.PitchScale = pitch; p.Play(); break;
                    case AudioStreamPlayer3D p: p.Stream = stream; p.Bus = bus; p.PitchScale = pitch; p.Play(); break;
                }
            }

            public void Stop()
            {
                switch (Player)
                {
                    case AudioStreamPlayer p: p.Stop(); p.Stream = null; break;
                    case AudioStreamPlayer2D p: p.Stop(); p.Stream = null; break;
                    case AudioStreamPlayer3D p: p.Stop(); p.Stream = null; break;
                }
            }
        }

        #region Music

        public static void AddMusic(string fileName, float delay = 0, float volume = 1, Node father = null, float minDis = 1, float maxDis = 10)
            => AddMusic(fileName, AssetAssistant.AddressableGet<AudioStream>(fileName), volume, delay, father, minDis, maxDis);

        /// <summary>播放已经拿到的音乐资源；同一个 key 正在播放时忽略</summary>
        public static void AddMusic(string key, AudioStream stream, float volume, float delay = 0, Node father = null, float minDis = 1, float maxDis = 10)
        {
            if (stream == null || IsMusicPlaying(key)) return;
            Wake();
            SetLoop(stream);
            var voice = GetVoice(father, volume, minDis, maxDis);
            voice.IsSound = false;
            MusicVoices[key] = voice;
            _root.StartCoroutine(PlayMusic(key, voice, stream, delay));
        }

        /// <summary>淡出并停止音乐</summary>
        public static void EndMusic(string fileName, float fadeTime = 2f)
        {
            if (!MusicVoices.Remove(fileName, out var voice) || !voice.Valid) return;
            _root.StartCoroutine(FadeOut(voice, fadeTime));
        }

        public static bool IsMusicPlaying(string key)
        {
            if (!MusicVoices.TryGetValue(key, out var voice)) return false;
            if (voice.Valid) return true;
            MusicVoices.Remove(key); // 挂点节点已释放
            return false;
        }

        /// <summary>音乐总音量 0~1</summary>
        public static void ChangeMusicVolume(float volume) => SetBusVolume(MusicBus, volume);

        /// <summary>音效总音量 0~1</summary>
        public static void ChangeSoundVolume(float volume) => SetBusVolume(SoundBus, volume);

        private static void SetBusVolume(string bus, float volume)
        {
            Wake();
            int index = AudioServer.GetBusIndex(bus);
            volume = Mathf.Clamp(volume, 0f, 1f);
            AudioServer.SetBusMute(index, volume <= 0f);
            if (volume > 0f) AudioServer.SetBusVolumeLinear(index, volume);
        }

        private static void SetLoop(AudioStream stream)
        {
            switch (stream)
            {
                case AudioStreamOggVorbis ogg: ogg.Loop = true; break;
                case AudioStreamMP3 mp3: mp3.Loop = true; break;
                case AudioStreamWav { LoopMode: AudioStreamWav.LoopModeEnum.Disabled } wav:
                    wav.LoopBegin = 0;
                    wav.LoopEnd = (int)(wav.GetLength() * wav.MixRate);
                    wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                    break;
            }
        }

        private static IEnumerator PlayMusic(string key, Voice voice, AudioStream stream, float delay)
        {
            if (delay > 0) yield return new WaitForSeconds(delay);
            if (voice.Valid && MusicVoices.TryGetValue(key, out var current) && current == voice) voice.Play(stream, MusicBus, 1f);
        }

        private static IEnumerator FadeOut(Voice voice, float fadeTime)
        {
            float start = voice.Volume;
            ulong begin = Time.GetTicksMsec();
            while (voice.Valid)
            {
                float t = fadeTime <= 0 ? 1f : (Time.GetTicksMsec() - begin) / (fadeTime * 1000f);
                if (t >= 1f) break;
                voice.Volume = start * (1f - t);
                yield return null;
            }
            Recycle(voice);
        }

        #endregion

        #region Sound

        /// <param name="types">变体数量：大于 1 时随机播放 fileName1 ~ fileNameN</param>
        /// <param name="pitchRandom">音高随机幅度，0.1 表示 ±10%，避免重复音效听起来机械</param>
        public static void AddSound(string fileName, float delayTime = 0, float volume = 1, int types = 1,
            Node father = null, float minDis = 1, float maxDis = 10, float pitchRandom = 0f)
        {
            Wake();
            string tag = father == null ? fileName : fileName + father.GetInstanceId();
            if (_activeSounds >= MaxSounds || SoundCheck.Contains(tag)) return;

            string soundName = types > 1 ? fileName + GD.RandRange(1, types) : fileName;
            var stream = AssetAssistant.AddressableGet<AudioStream>(soundName);
            if (stream == null) return; // 加载失败时不能留下去重标记，否则之后再也播不出来

            SoundCheck.Add(tag);
            _activeSounds++;
            var voice = GetVoice(father, volume, minDis, maxDis);
            voice.IsSound = true;
            float pitch = pitchRandom > 0f ? (float)GD.RandRange(1.0 - pitchRandom, 1.0 + pitchRandom) : 1f;
            voice.Play(stream, SoundBus, pitch);
            _root.StartCoroutine(FinishSound(voice, stream, tag, delayTime, pitch));
            if (delayTime > 0f) voice.Stop();
        }

        private static IEnumerator FinishSound(Voice voice, AudioStream stream, string tag, float delay, float pitch)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            else yield return null;
            SoundCheck.Remove(tag);
            if (delay > 0f && voice.Valid) voice.Play(stream, SoundBus, pitch);

            // 按真实时间回收：慢动作或暂停时音效仍在正常播放
            yield return new WaitForSecondsRealtime(stream.GetLength() / pitch + 0.1);
            _activeSounds--;
            Recycle(voice);
        }

        #endregion

        #region 播放器池

        private static Voice GetVoice(Node father, float volume, float minDis, float maxDis)
        {
            int kind = father switch { Node3D => 2, Node2D => 1, _ => 0 };
            Voice voice = null;
            while (voice == null && Free[kind].TryPop(out var pooled))
                if (pooled.Valid) voice = pooled; // 挂点节点释放时播放器会一起释放，跳过
            voice ??= new Voice
            {
                Kind = kind,
                Player = kind switch { 2 => new AudioStreamPlayer3D(), 1 => new AudioStreamPlayer2D(), _ => new AudioStreamPlayer() },
            };

            if (voice.Player is AudioStreamPlayer3D p3) (p3.UnitSize, p3.MaxDistance) = (minDis, maxDis);
            if (voice.Player is AudioStreamPlayer2D p2) p2.MaxDistance = maxDis;
            voice.Volume = Mathf.Clamp(volume, 0f, 1f);
            voice.Player.GetParent()?.RemoveChild(voice.Player);
            (father ?? _root).AddChild(voice.Player);
            return voice;
        }

        private static void Recycle(Voice voice)
        {
            if (!voice.Valid) return;
            voice.Stop();
            if (voice.Player.GetParent() != _root)
            {
                voice.Player.GetParent()?.RemoveChild(voice.Player);
                _root.AddChild(voice.Player);
            }
            Free[voice.Kind].Push(voice);
        }

        public static void Wake()
        {
            if (GodotObject.IsInstanceValid(_root)) return;
            EnsureBus(MusicBus);
            EnsureBus(SoundBus);
            _root = new Node { Name = "AudioManager" }; // 继承 HowRoot 的 Always，暂停时音乐不断
            HowRoot.Instance.AddChild(_root);
        }

        private static void EnsureBus(string bus)
        {
            if (AudioServer.GetBusIndex(bus) >= 0) return;
            AudioServer.AddBus();
            int index = AudioServer.BusCount - 1;
            AudioServer.SetBusName(index, bus);
            AudioServer.SetBusSend(index, "Master");
        }

        #endregion
    }
}
