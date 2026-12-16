using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
namespace HowFrame
{

public class BufferDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>>
{
	private readonly int _capacity;
	private readonly Dictionary<TKey, TValue> _dict = new();
	private Queue<TKey> _queue = new();

	public BufferDictionary(int capacity)
	{
		if (capacity <= 0) throw new ArgumentException("容量必须大于 0");
		_capacity = capacity;
	}

	public int Count => _dict.Count;
	public bool IsFull => _dict.Count == _capacity;

	public void Add(TKey key, TValue value)
	{
		if (_dict.ContainsKey(key))
		{
			_dict[key] = value;
			return;
		}

		if (_dict.Count >= _capacity)
		{
			var oldestKey = _queue.Dequeue();
			_dict.Remove(oldestKey);
		}

		_dict[key] = value;
		_queue.Enqueue(key);
	}

	public TValue this[TKey key]
	{
		get => _dict[key];
		set => Add(key, value); // 已有的 key 覆盖，新的 key 追加
	}

	public bool ContainsKey(TKey key) => _dict.ContainsKey(key);
	public bool TryGetValue(TKey key, out TValue value) => _dict.TryGetValue(key, out value);

	public bool Remove(TKey key)
	{
		if (_dict.Remove(key))
		{
			_queue = new Queue<TKey>(_queue.Where(k => !EqualityComparer<TKey>.Default.Equals(k, key))); // 同步移除队列中的 key，保持插入顺序
			return true;
		}
		return false;
	}

	public void Clear()
	{
		_dict.Clear();
		_queue.Clear();
	}

	public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => _dict.GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
}
