## In Depth
PolyCurve.Fillet fillets the corners of a planar PolyCurve with the given radius. The clockwise_corners input chooses which corners are filleted: true fillets corners where the curve turns clockwise (relative to the curve normal), false fillets anti-clockwise corners. In the example below, four points are joined into a closed PolyCurve with PolyCurve.ByPoints, a number slider sets the fillet radius, and a Boolean sets clockwise_corners.
___
## Example File

![Fillet](./Autodesk.DesignScript.Geometry.PolyCurve.Fillet_img.jpg)

