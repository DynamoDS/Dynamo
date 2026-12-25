## In Depth
`Geometry.OrientedBoundingBox` returns a minimum-volume, oriented box defined by the geometry it contains. A BoundingBox is not displayed, but it can be returned as a PolySurface using the `BoundingBox.ToPolySurface` node. 

In the example below, an oriented BoundingBox is created for a scaled and rotated sphere and displayed as a Cuboid using `BoundingBox.ToCuboid`.
___
## Example File

![Geometry.OrientedBoundingBox](./Autodesk.DesignScript.Geometry.Geometry.OrientedBoundingBox_img.jpg)