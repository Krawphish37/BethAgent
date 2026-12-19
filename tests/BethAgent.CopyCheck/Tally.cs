using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

sealed class Tally
{
    public long Count; public string Detail = ""; readonly List<uint> _examples = new(); uint _lowest = uint.MaxValue;
    public void Add(uint formId, string detail)
    {
        lock (this)
        {
            Count++;
            // The same example whatever order the threads ran in: the lowest FormID's detail, the five lowest FormIDs
            if (formId <= _lowest) { _lowest = formId; Detail = detail; }
            _examples.Add(formId);
            if (_examples.Count > 64) { _examples.Sort(); _examples.RemoveRange(5, _examples.Count - 5); }
        }
    }
    public void Merge(Tally o)
    {
        lock (this)
        {
            Count += o.Count;
            if (o._lowest <= _lowest) { _lowest = o._lowest; Detail = o.Detail; }
            _examples.AddRange(o._examples);
        }
    }
    public string ExampleText() { lock (this) { _examples.Sort(); return string.Join(" ", _examples.Distinct().Take(5).Select(f => f.ToString("X8"))); } }
}
