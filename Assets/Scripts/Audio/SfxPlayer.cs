using System;
using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Audio
{
    /// <summary>
    /// 音效挂接：全部走 Resources.Load，音频没导入时静默跳过（不抛异常、不刷错误日志）。
    /// 对应磁盘路径 Assets/Resources/Audio/SFX/{shoot,hit,kill,hurt,upgrade}.wav 和 Audio/BGM/main.mp3。
    /// 播放用 2D 声音（不做距离衰减），挂在一个常驻对象上复用固定数量的 AudioSource，不每次新建对象。
    /// </summary>
    public sealed class SfxPlayer : MonoBehaviour
    {
        private const string ShootPath = "Audio/SFX/shoot";
        private const string HitPath = "Audio/SFX/hit";
        private const string KillPath = "Audio/SFX/kill";
        private const string HurtPath = "Audio/SFX/hurt";
        private const string UpgradePath = "Audio/SFX/upgrade";
        private const string PortalPath = "Audio/SFX/portal";
        private const string BgmPath = "Audio/BGM/main";
        private const int VoiceCount = 8;

        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private static SfxPlayer _instance;

        /// <summary>音效总音量（0~1）。</summary>
        public static float SfxVolume { get; set; } = 1f;

        /// <summary>BGM 音量（0~1）。</summary>
        public static float BgmVolume { get; set; } = 0.6f;

        private AudioSource[] _voices;
        private int _nextVoice;
        private AudioSource _bgm;

        public static void PlayShoot() => Play(ShootPath);

        public static void PlayHit() => Play(HitPath);

        public static void PlayKill() => Play(KillPath);

        public static void PlayHurt() => Play(HurtPath);

        public static void PlayUpgrade() => Play(UpgradePath);

        /// <summary>入口激活音；音频没导入时静默跳过。</summary>
        public static void PlayPortal() => Play(PortalPath);

        /// <summary>BGM 循环播放入口：已经在播同一首时不会重播；音频缺失时什么都不做。</summary>
        public static void PlayBgmLoop()
        {
            try
            {
                AudioClip clip = Load(BgmPath);
                if (clip == null) return;

                SfxPlayer player = Instance;
                if (player == null || player._bgm == null) return;

                AudioSource bgm = player._bgm;
                if (bgm.clip == clip && bgm.isPlaying) return;
                bgm.clip = clip;
                bgm.loop = true;
                bgm.volume = Mathf.Clamp01(BgmVolume);
                bgm.Play();
            }
            catch (Exception)
            {
                // 表现层：音频缺失或播放环境异常时静默跳过，不影响玩法。
            }
        }

        private static void Play(string resourcePath)
        {
            try
            {
                AudioClip clip = Load(resourcePath);
                if (clip == null) return;

                SfxPlayer player = Instance;
                if (player == null) return;

                AudioSource voice = player.NextVoice();
                if (voice == null) return;
                voice.clip = clip;
                voice.volume = Mathf.Clamp01(SfxVolume);
                voice.Play();
            }
            catch (Exception)
            {
                // 表现层：音频缺失或播放环境异常时静默跳过，不影响玩法。
            }
        }

        /// <summary>只缓存加载成功的片段：没导入的音频每次都重新找一遍，导入后能立刻生效。</summary>
        private static AudioClip Load(string resourcePath)
        {
            if (Clips.TryGetValue(resourcePath, out AudioClip cached) && cached != null) return cached;

            AudioClip clip = Resources.Load<AudioClip>(resourcePath);
            if (clip != null) Clips[resourcePath] = clip;
            return clip;
        }

        private static SfxPlayer Instance
        {
            get
            {
                if (_instance != null) return _instance;

                var go = new GameObject("SfxPlayer");
                if (Application.isPlaying) DontDestroyOnLoad(go);
                _instance = go.AddComponent<SfxPlayer>();
                return _instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Clips.Clear();
            _instance = null;
            SfxVolume = 1f;
            BgmVolume = 0.6f;
        }

        private void Awake()
        {
            _voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++) _voices[i] = CreateSource(false);
            _bgm = CreateSource(true);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private AudioSource CreateSource(bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            return source;
        }

        private AudioSource NextVoice()
        {
            if (_voices == null || _voices.Length == 0) return null;

            AudioSource voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            return voice;
        }
    }
}
