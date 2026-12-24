using DevInstance.WebServiceToolkit.Common.Model;
using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Shared.Model.Core;

public class IntFlags : List<Int32>
{
    public static IntFlags FromInt(int value)
    {
        var result = new IntFlags();

        int count = 32;
        int flag = 1;
        for (int i = 9; i < count; i++)
        {
            if ((value & flag) != 0)
            {
                result.Add(flag);
            }
            flag <<= 1;
        }
        return result;
    }

    public override string ToString()
    {
        return ToInt().ToString(/*"X"*/);
    }

    public Int32 ToInt()
    {
        Int32 result = 0;
        foreach (var value in this)
        {
            result |= value;
        }
        return result;
    }

    public static bool operator ==(IntFlags left, Int32 right)
    {
        return (left.ToInt() & right) != 0;
    }

    public static bool operator !=(IntFlags left, Int32 right)
    {
        return (left.ToInt() & right) == 0;
    }

    public override bool Equals(object obj)
    {
        return this.ToInt().Equals(obj);
    }

    public override int GetHashCode()
    {
        return base.GetHashCode();
    }
}
