using System;
using System.Collections.Generic;
using Godot;

namespace HowFrame
{
    /// <summary>
    /// 节点对象池：Get 取出（没有空闲的就新建），Put 归还。归还的节点会移出场景树，不再处理和渲染。
    /// </summary>
    public sealed class ObjectPool<T> : IDisposable where T : Node
    {
        private readonly Stack<T> _free = new();
        private readonly Func<T> _create;
        private readonly Action<T> _onGet;
        private readonly Action<T> _onPut;

        public int FreeCount => _free.Count;

        public ObjectPool(Func<T> create, Action<T> onGet = null, Action<T> onPut = null, int preload = 0)
        {
            _create = create ?? throw new ArgumentNullException(nameof(create));
            _onGet = onGet;
            _onPut = onPut;
            for (int i = 0; i < preload; i++) _free.Push(create());
        }

        public ObjectPool(PackedScene scene, Action<T> onGet = null, Action<T> onPut = null, int preload = 0)
            : this(() => scene.Instantiate<T>(), onGet, onPut, preload) { }

        public T Get(Node parent = null)
        {
            T obj = null;
            while (obj == null && _free.TryPop(out var pooled))
                if (GodotObject.IsInstanceValid(pooled)) obj = pooled;
            obj ??= _create();
            parent?.AddChild(obj);
            _onGet?.Invoke(obj);
            return obj;
        }

        public void Put(T obj)
        {
            if (!GodotObject.IsInstanceValid(obj) || _free.Contains(obj)) return;
            _onPut?.Invoke(obj);
            obj.GetParent()?.RemoveChild(obj);
            _free.Push(obj);
        }

        /// <summary>空闲数量超过 size 时释放多余的</summary>
        public void Trim(int size)
        {
            while (_free.Count > size)
            {
                var obj = _free.Pop();
                if (GodotObject.IsInstanceValid(obj)) obj.QueueFree();
            }
        }

        public void Dispose() => Trim(0);
    }
}
