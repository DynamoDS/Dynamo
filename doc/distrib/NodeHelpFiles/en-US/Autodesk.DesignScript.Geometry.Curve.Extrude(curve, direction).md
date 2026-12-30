## In Depth
`Curve.Extrude (curve, direction)` extrudes an input curve using an input vector to determine the direction of the extrusion. The length of the vector is used for the extrusion distance. 

In the example below, we first create a NurbsCurve using a `NurbsCurve.ByControlPoints` node, with four points defined by Number and List Create nodes as the input. A Number node sets the Z component of a `Vector.ByCoordinates` node, giving a vector of length 5 pointing up. This vector is then used as the `direction` input in a `Curve.Extrude` node.
___
## Example File

![Curve.Extrude(curve, direction)](./Autodesk.DesignScript.Geometry.Curve.Extrude(curve,%20direction)_img.jpg)