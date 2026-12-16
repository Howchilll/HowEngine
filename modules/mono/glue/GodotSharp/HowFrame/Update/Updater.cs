using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace HowFrame
{
    /// <summary>
    /// 统一的 60Hz 逻辑节拍：用累加器补帧，渲染帧率高于或低于 60 时逻辑频率都保持稳定。
    /// 主线程回调逐个执行；System 回调放到后台线程，上一拍没跑完时跳过这一拍。
    /// </summary>
    public class Updater
    {
        public const int BaseFPS = 60;
        private const double FrameDelta = 1.0 / BaseFPS;
        private const int MaxCatchUp = 4; // 卡顿后最多连补 4 拍，避免越补越卡

        private static Updater _instance;
        public static Updater Instance => _instance ??= new Updater();

        private static int _frameCount;
        public static bool Should30 => _frameCount % 2 == 0;
        public static bool Should15 => _frameCount % 4 == 0;
        public static bool Should1 => _frameCount % 60 == 0;

        private volatile bool _systemBusy;
        private double _accumulator;

        private readonly List<UpdateHelper> _mainHelpers = new();
        private readonly List<UpdateHelper> _systemHelpers = new();
        private readonly List<UpdateHelper> _mainSnapshot = new();
        private Action _staticMainUpdate;
        private Action _staticSystemUpdate;

        private Updater() => MonoAssistant.AddUpdate(OnFrame);

        internal void Register(UpdateHelper helper)
        {
            var list = helper.IsSystemUpdate ? _systemHelpers : _mainHelpers;
            if (!list.Contains(helper)) list.Add(helper);
        }

        internal void Unregister(UpdateHelper helper)
        {
            _systemHelpers.Remove(helper);
            _mainHelpers.Remove(helper);
        }

        internal void RegisterStatic(Action mainUpdate, Action systemUpdate)
        {
            _staticMainUpdate += mainUpdate;
            _staticSystemUpdate += systemUpdate;
        }

        private void OnFrame()
        {
            if (HowRoot.Tree.Paused) return;
            _accumulator = Math.Min(_accumulator + HowRoot.Instance.GetProcessDeltaTime(), FrameDelta * MaxCatchUp);
            while (_accumulator >= FrameDelta)
            {
                _accumulator -= FrameDelta;
                Tick();
            }
        }

        private void Tick()
        {
            _frameCount++;
            RunSystem();

            // 遍历快照：回调里可以放心新建或释放 UpdateHelper
            _mainSnapshot.Clear();
            _mainSnapshot.AddRange(_mainHelpers);
            foreach (var helper in _mainSnapshot) Run(helper, _frameCount);
            HowRoot.InvokeSafe(_staticMainUpdate, "UpdateAssistant");
        }

        private void RunSystem()
        {
            if (_systemBusy || (_systemHelpers.Count == 0 && _staticSystemUpdate == null)) return;
            _systemBusy = true;
            var helpers = _systemHelpers.ToArray();
            var callbacks = _staticSystemUpdate;
            int frame = _frameCount;
            _ = Task.Run(() =>
            {
                try
                {
                    foreach (var helper in helpers) Run(helper, frame);
                    HowRoot.InvokeSafe(callbacks, "SystemUpdate");
                }
                finally
                {
                    _systemBusy = false;
                }
            });
        }

        private static void Run(UpdateHelper helper, int frame)
        {
            if (!helper.IsActiveForCurrentFrame(frame)) return;
            try { helper.InvokeInternal(); }
            catch (Exception e) { HowLog.Exception(e); }
        }
    }
}
