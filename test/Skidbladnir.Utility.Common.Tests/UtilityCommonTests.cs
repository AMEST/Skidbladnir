using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Skidbladnir.Utility.Common.Tests
{
    public class UtilityCommonTests
    {
        [Fact]
        public void RequiresThrowStandardArgumentExceptions()
        {
            var nullException = Assert.Throws<ArgumentNullException>(() => ((object)null).ArgumentNotNull("value"));
            Assert.Equal("value", nullException.ParamName);

            Assert.Throws<ArgumentNullException>(() => Requires.ObjectNotNull(null, "custom message"));
            Assert.Throws<ArgumentException>(() => Requires.StringNotNullOrEmpty(null));
            Assert.Throws<ArgumentException>(() => Requires.StringNotNullOrEmpty(""));
            Requires.StringNotNullOrEmpty("text");
        }

        [Fact]
        public void DeepCloneCopiesNestedObjectsAndArrays()
        {
            var source = new Container
            {
                Name = "source",
                Values = new List<int> { 1, 2, 3 },
                Child = new Child { Value = "child" }
            };

            var clone = source.DeepClone();

            clone.Name = "clone";
            clone.Values.Add(4);
            clone.Child.Value = "changed";

            Assert.Equal("source", source.Name);
            Assert.Equal(new[] { 1, 2, 3 }, source.Values);
            Assert.Equal("child", source.Child.Value);
        }

        [Fact]
        public async Task TryDoAsyncSwallowsAllowedFailures()
        {
            var result = await Try.DoAsync<int>(() => Task.FromException<int>(new InvalidOperationException()));
            Assert.Equal(0, result);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Try.DoAsync<int>(() => Task.FromException<int>(new InvalidOperationException()),
                    exception => exception is ArgumentException));
        }

        [Fact]
        public void PluralizationHandlesBasicWords()
        {
            Assert.Equal("cats", "cat".Plural());
            Assert.Equal("children", "child".Plural());
            Assert.Equal("boxes", "box".Plural());
        }

        private sealed class Container
        {
            public string Name { get; set; }
            public List<int> Values { get; set; }
            public Child Child { get; set; }
        }

        private sealed class Child
        {
            public string Value { get; set; }
        }
    }
}
