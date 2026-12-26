// <copyright file="CombinedElement.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.AttributeSystem;

/// <summary>
/// An element which combines two elements into one.
/// </summary>
public class CombinedElement : IElement, IDisposable
{
    private readonly IElement _element1;
    private readonly IElement _element2;

    /// <summary>
    /// Initializes a new instance of the <see cref="CombinedElement"/> class.
    /// </summary>
    /// <param name="element1">The first element.</param>
    /// <param name="element2">The second element.</param>
    /// <exception cref="ArgumentException">The aggregate type of both elements need to match.</exception>
    public CombinedElement(IElement element1, IElement element2)
    {
        if (element1.AggregateType != element2.AggregateType)
        {
            throw new ArgumentException($"The aggregate type of both elements need to match. Element1: {element1.AggregateType}, Element2: {element2.AggregateType}");
        }

        this._element1 = element1;
        this._element2 = element2;
        this._element1.ValueChanged += this.OnElementValueChanged;
        this._element2.ValueChanged += this.OnElementValueChanged;
    }

    /// <inheritdoc />
    public event EventHandler? ValueChanged;

    /// <inheritdoc />
    public float Value => this._element1.Value + this._element2.Value;

    /// <inheritdoc />
    public AggregateType AggregateType => this._element1.AggregateType;

    /// <inheritdoc/>
    public override string ToString()
    {
        return $"{this.Value} ({this.AggregateType})";
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Detaches from the combined elements, which may live as long as the game configuration, and disposes
    /// those which are disposable themselves. The value can still be read afterwards.
    /// </remarks>
    public void Dispose()
    {
        this.Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases unmanaged and - optionally - managed resources.
    /// </summary>
    /// <param name="disposing"><c>true</c> to release both managed and unmanaged resources; <c>false</c> to release only unmanaged resources.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        this._element1.ValueChanged -= this.OnElementValueChanged;
        this._element2.ValueChanged -= this.OnElementValueChanged;
        (this._element1 as IDisposable)?.Dispose();
        (this._element2 as IDisposable)?.Dispose();
    }

    private void OnElementValueChanged(object? sender, EventArgs eventArgs) => this.ValueChanged?.Invoke(this, EventArgs.Empty);
}
